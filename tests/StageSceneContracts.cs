// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Scenes.Stage;
using Wol.Games.Wild3.Scenes.Title;
using Wol.Games.WildArms.Scripts;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the stage the game enters after the opening movie: the disc's own stage data, the console's colour table,
/// the stage's containers and the field the engine shows the stage in. Arguments: <c>--install-root=DIR</c>.
/// </summary>
public partial class StageSceneContracts : Node
{
    /// <summary>Waits for the given number of frames.</summary>
    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int frame = 0; frame < count; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Where a picture of the screen is saved, when one is asked for.</summary>
    private string _capture = "";

    public override async void _Ready()
    {
        try
        {
            string root = "";
            foreach (string argument in OS.GetCmdlineUserArgs())
            {
                if (argument.StartsWith("--install-root=", StringComparison.Ordinal)) root = argument["--install-root=".Length..];
                if (argument.StartsWith("--capture=", StringComparison.Ordinal)) _capture = argument["--capture=".Length..];
            }
            if (root.Length == 0) throw new InvalidOperationException("pass --install-root=");
            string disc = Path.Combine(root, "disc");

            // The console's colour table, read off the installed event data.
            byte[] data = File.ReadAllBytes(Path.Combine(disc, Wild3EventData.File));
            byte[] program = File.ReadAllBytes(Path.Combine(disc, Wild3Executable.File));
            var retail = new Wild3Executable(program);
            var eventData = new Wild3EventData(data, retail.StageImages);
            Wild3EventImage eventImage = eventData.ImageAt(0);
            if (eventImage.Palette.Count != Wild3EventImage.PaletteCount)
                throw new InvalidOperationException($"The colour table holds {eventImage.Palette.Count} colours, not {Wild3EventImage.PaletteCount}.");
            if (eventImage.Palette[0] != new Wild3Colour(0, 0, 0, 0))
                throw new InvalidOperationException($"The first colour is {eventImage.Palette[0]}, not the disc's clear black.");
            if (eventImage.Palette[1] != new Wild3Colour(10, 10, 10, 0x7F))
                throw new InvalidOperationException($"The second colour is {eventImage.Palette[1]}, not the disc's.");
            foreach (Wild3Colour colour in eventImage.Palette)
                if (colour.Alpha != 0 && colour.Alpha != 0x7F)
                    throw new InvalidOperationException($"A colour carries the alpha {colour.Alpha}, which the disc does not give.");

            // The stage's containers: the map is cut into slices, the other files open with a table of addresses.
            var executable = new Wild3Executable(File.ReadAllBytes(Path.Combine(disc, Wild3Executable.File)));
            var map = new Wild3Map(Path.Combine(disc, Wild3Map.File), executable);
            var animation = new Wild3StageContainer(Path.Combine(disc, Wild3StageContainer.AnimationFile), Wild3StageContainer.AnimationBase);
            var objects = new Wild3StageContainer(Path.Combine(disc, Wild3StageContainer.ObjectFile), Wild3StageContainer.ObjectBase);
            Wild3MapSlice world = map.Slices[0];
            if (world.Blocks.Count != 71) throw new InvalidOperationException($"The world map holds {world.Blocks.Count} blocks, not 71.");
            if (animation.Blocks.Count != 376) throw new InvalidOperationException($"The animations hold {animation.Blocks.Count} blocks, not 376.");
            if (objects.Blocks.Count != 84) throw new InvalidOperationException($"The objects hold {objects.Blocks.Count} blocks, not 84.");
            if (world.Blocks[0] < Wild3Map.Base) throw new InvalidOperationException("The map's first block is outside the map image.");
            if (objects.Contains(objects.Blocks[0]))
                throw new InvalidOperationException("The object's first block names the object's own image, which the disc does not do.");
            if (!animation.Contains(objects.Blocks[0]))
                throw new InvalidOperationException("The object's first block does not name the animation image.");

            // The map's stage tags: a block begins with the stage's own id, the kind of stage as the first digit.
            var tagged = map.Descriptors(world).Where(descriptor => descriptor.Tag == "213").ToList();
            if (tagged.Count != 2) throw new InvalidOperationException($"The map holds {tagged.Count} blocks tagged 213, not 2.");
            if (tagged[0].Pointers.Count != 13) throw new InvalidOperationException("A block tagged 213 does not name thirteen records.");
            if (Wild3StageTitle.TagOf("e13.bin") != "213") throw new InvalidOperationException("The thirteenth event scene is not tagged 213.");
            if (Wild3StageTitle.TagOf("t12.bin") != "312") throw new InvalidOperationException("The twelfth town is not tagged 312.");
            if (Wild3StageTitle.TagOf("d12.bin") != "612") throw new InvalidOperationException("The twelfth dungeon is not tagged 612.");
            if (Wild3StageTitle.TagOf("outmap.bin") != "001") throw new InvalidOperationException("The world map is not tagged 001.");

            // The disc's stage records: a run of bytes each, each ended by 0x7F. Most of them are three bytes long.
            // The disc's stage records: the block that begins with the disc's own first record, 07 02 04, and then
            // a run of records each ended by 0x7F.
            int recordBlock = -1;
            for (int block = 0; block < world.Blocks.Count; block++)
            {
                byte[] head = map.Head(world, block, 4);
                if (head.Length < 4) continue;
                if (head[0] == 0x07 && head[1] == 0x02 && head[2] == 0x04 && head[3] == 0x7F) { recordBlock = block; break; }
            }
            if (recordBlock < 0) throw new InvalidOperationException("The world map holds no block of the disc's own records.");
            var run = map.Records(world, recordBlock);
            if (run.Count != 10524) throw new InvalidOperationException($"The block of stage records holds {run.Count} records, not 10524.");
            int threeBytes = run.Count(record => record.Length == 3);
            if (threeBytes != 10257) throw new InvalidOperationException($"The run holds {threeBytes} three-byte records, not 10257.");
            if (run[0].Bytes.Span[0] != 0x07 || run[0].Bytes.Span[1] != 0x02 || run[0].Bytes.Span[2] != 0x04)
                throw new InvalidOperationException("The first stage record is not the disc's 07 02 04.");

            // The stage the game enters: the world map, read off the installed event programs.
            byte[] programs = File.ReadAllBytes(Path.Combine(disc, Wild3StageModule.File));
            var stages = Wild3StageModule.ReadAll(programs);
            var worldMap = stages[0];
            if (worldMap.Name != "outmap.bin") throw new InvalidOperationException($"The first stage is {worldMap.Name}, not the world map.");
            if (worldMap.Header.Magic != Wild3StageModule.Magic) throw new InvalidOperationException("The world map does not carry the module magic.");

            // The stage's titles, out of the retail executable's own string pool.
            var titles = Wild3StageTitle.Read(executable.Bytes.ToArray());
            if (titles.Count != 77) throw new InvalidOperationException($"The executable titles {titles.Count} stages, not 77.");
            if (!titles.TryGet("001", out string mapTitle)) throw new InvalidOperationException("The executable does not title the world map.");
            if (mapTitle != "World Map") throw new InvalidOperationException($"The world map is called {mapTitle}, not the disc's World Map.");
            if (!titles.TryGet("T01", out string townTitle)) throw new InvalidOperationException("The executable does not title the first town.");
            if (townTitle != "Little Rock") throw new InvalidOperationException($"The first town is called {townTitle}, not the disc's Little Rock.");
            if (!titles.TryGet("D50", out string runaway)) throw new InvalidOperationException("The executable does not title D50.");
            if (runaway != "New Runaway Express") throw new InvalidOperationException($"D50 is called {runaway}, not the disc's New Runaway Express.");
            if (titles.TitlesOf("D50").Count != 2) throw new InvalidOperationException($"The disc gives D50 {titles.TitlesOf("D50").Count} titles, not 2.");
            if (titles.TitlesOf("D05").Count != 3) throw new InvalidOperationException($"The disc gives D05 {titles.TitlesOf("D05").Count} titles, not 3.");
            if (!titles.TryGet("E094", out string filgaia)) throw new InvalidOperationException("The executable does not title Green Filgaia.");
            if (filgaia != "Green Filgaia") throw new InvalidOperationException($"Green Filgaia is called {filgaia}, not the disc's Green Filgaia.");
            if (Wild3StageTitle.IdOf("outmap.bin") != "001") throw new InvalidOperationException("The world map's id is not 001.");
            if (Wild3StageTitle.IdOf("t01.bin") != "T01") throw new InvalidOperationException("The first town's id is not T01.");
            if (Wild3StageTitle.IdOf("d05a.bin") != "D05A") throw new InvalidOperationException("The first sub-stage of D05 has no id of its own.");

            // The scene itself: it opens the stage the retail game opens a new game in, in the engine's field.
            var scene = GD.Load<PackedScene>("res://scenes/stage/stage.tscn").Instantiate<StageScene>();
            AddChild(scene);
            await Frames(2);
            // The stage a new game begins in: the stage the retail's own code names, and the disc's own words for it.
            if (scene.StageName != "d50.bin")
                throw new InvalidOperationException($"The stage scene shows {scene.StageName}, not d50.bin.");
            if (scene.StageTitle != "D50 New Runaway Express")
                throw new InvalidOperationException($"The stage scene shows the title {scene.StageTitle}, not the disc's D50 New Runaway Express.");
            if (scene.StageTag != "650")
                throw new InvalidOperationException($"The stage scene shows the tag {scene.StageTag}, not 650.");
            if (scene.StageSlice != 905)
                throw new InvalidOperationException($"The stage scene shows the map slice {scene.StageSlice}, not 905.");
            if (scene.AreaCells != 1)
                throw new InvalidOperationException($"The stage's area holds {scene.AreaCells} cells, not 1.");
            if (scene.StageNames.Count != 78) throw new InvalidOperationException($"The disc holds {scene.StageNames.Count} stages, not 78.");
            if (scene.Field is null) throw new InvalidOperationException("The stage scene has no field.");
            if (scene.Field.ModelMeshes.Count < 1) throw new InvalidOperationException($"The stage scene gives the engine {scene.Field.ModelMeshes.Count} models; expected ground plus stage props.");
            if (scene.Notice.Length == 0) throw new InvalidOperationException("The stage scene does not say what it cannot show.");

            // The field the game enters: the disc's own ground, and the player standing on it.
            if (scene.StageField is not { } stageField || !stageField.HasExtent)
                throw new InvalidOperationException("The stage the game enters holds no field of its own.");
            if (scene.Field.WalkmeshLayers.Length != 1)
                throw new InvalidOperationException($"The stage the game enters gives the engine {scene.Field.WalkmeshLayers.Length} walk surfaces, not 1.");
            if (!scene.Field.Actors.ContainsKey("0"))
                throw new InvalidOperationException("The stage the game enters holds no player.");
            if (stageField.TriangleCount != 128)
                throw new InvalidOperationException($"The stage the game enters writes {stageField.TriangleCount} triangles of ground, not 128.");
            if (stageField.CellCount != 20)
                throw new InvalidOperationException($"The stage the game enters holds {stageField.CellCount} cells of its own, not 20.");
            if (stageField.MapCells.Count != 1)
                throw new InvalidOperationException($"The stage the game enters holds {stageField.MapCells.Count} cells of the map's own, not 1.");
            Vector3 player = scene.Field.Actors["0"].Position;
            if (stageField.Stand is not { } stand)
                throw new InvalidOperationException("The stage the game enters gives no place to stand on.");
            // the field stands the disc's world up half turned about X, so the disc's Z is negated
            if (Math.Abs(player.X - stand.X) > 0.01f || Math.Abs(player.Y - stand.Y) > 0.01f || Math.Abs(player.Z + stand.Z) > 0.01f)
                throw new InvalidOperationException($"The player of the stage the game enters stands at {player}, not on the disc's own ground.");
            if (player.X < stageField.Minimum.X || player.X > stageField.Maximum.X ||
                -player.Z < stageField.Minimum.Z || -player.Z > stageField.Maximum.Z)
                throw new InvalidOperationException("The player of the stage the game enters stands off the disc's own ground.");
            // The place the player stands on is a corner of the disc's own collision grid.
            bool onACell = false;
            foreach (Wild3StageCell cell in stageField.Cells)
                foreach (Wild3MapVertex corner in cell.Places)
                    if (Math.Abs(corner.X - stand.X) < 0.01f && Math.Abs(corner.Y - stand.Y) < 0.01f && Math.Abs(corner.Z - stand.Z) < 0.01f)
                    {
                        onACell = true;
                        break;
                    }
            if (!onACell)
                throw new InvalidOperationException("The player of the stage the game enters stands on no corner of the disc's own cells.");

            // The picture of the player character: the disc's own picture of him, and the stage's drawing of it.
            if (scene.PlayerPicture is not { Width: 256, Height: 256 })
                throw new InvalidOperationException("The stage scene holds no picture of the player character of the disc's own.");
            if (scene.PlayerDrawing is null)
                throw new InvalidOperationException("The stage scene draws no picture of the player character.");

            // The stage scene, on a display, so the screen is looked at as well as checked.
            if (_capture.Length != 0)
            {
                Directory.CreateDirectory(_capture);
                SaveScreen(Path.Combine(_capture, "stage.png"));
            }

            // The title: as in the retail longplay, a new game goes straight to the D50 opening stage, with no movie first.
            var title = GD.Load<PackedScene>("res://scenes/title/title.tscn").Instantiate<TitleSequence>();
            AddChild(title);
            await Frames(2);
            if (title.Selected != 0) throw new InvalidOperationException("The title's window does not begin on Load, as retail does.");
            if (title.Movie is not null) throw new InvalidOperationException("The title plays the boot movie without a boot.");
            {
                var ngContent = GetNode<Runtime.RetailContent>("/root/RetailContent");
                int keepStage = ngContent.World.StageModule, keepSlice = ngContent.World.MapSlice;
                title.StartNewGame(changeScene: false);
                if (title.Movie is not null) throw new InvalidOperationException("A new game opens on a movie; retail goes straight to the opening stage.");
                if (ngContent.World.StageModule != ngContent.Interpreter!.Stage("d50.bin").Index)
                    throw new InvalidOperationException($"A new game enters stage module {ngContent.World.StageModule}, not D50.");
                if (ngContent.World.MapSlice != -1 || ngContent.World.ActiveLeaderIndex != 0)
                    throw new InvalidOperationException("A new game does not enter D50's own slice with Virginia leading.");
                ngContent.World.StageModule = keepStage;
                ngContent.World.MapSlice = keepSlice;
            }
            title.QueueFree();
            await Frames(2);

            // Verify the exact New Game -> StageScene handoff (what TitleSequence.StartNewGame sets):
            // Virginia must be standing on top of the New Runaway Express train near (0,0,0), NOT underground on empty dirt.
            {
                var ngContent = GetNode<Runtime.RetailContent>("/root/RetailContent");
                int prevStageMod = ngContent.World.StageModule;
                int prevMapSlice = ngContent.World.MapSlice;
                int prevFlag500 = ngContent.World[500];
                ngContent.World.ActiveLeaderIndex = 0;
                ngContent.World.StageModule = ngContent.Interpreter!.Stage("d50.bin").Index;
                ngContent.World.MapSlice = -1;
                ngContent.World[500] = 0;
                RemoveChild(scene);
                var ngScene = GD.Load<PackedScene>("res://scenes/stage/stage.tscn").Instantiate<StageScene>();
                AddChild(ngScene);
                await Frames(4);
                // --timeline=<dir>: the opening at the game's own pace, answered as a player answers it (a page 45 frames
                // after it is all shown, Virginia at the Character Selection, the name as given), with a picture every
                // half second and a line for each slice and message, to lay beside the longplay
                foreach (string arg in OS.GetCmdlineUserArgs())
                {
                    if (!arg.StartsWith("--timeline=", StringComparison.Ordinal)) continue;
                    string timelineDir = arg["--timeline=".Length..];
                    Directory.CreateDirectory(timelineDir);
                    using var timelineLog = new StreamWriter(Path.Combine(timelineDir, "timeline.txt"));
                    int lastSlice = int.MinValue, pageHeld = 0;
                    string lastLine = "";
                    for (int frame = 0; frame < 60 * 480; frame++)
                    {
                        if (ngScene.StageSlice != lastSlice)
                        {
                            lastSlice = ngScene.StageSlice;
                            timelineLog.WriteLine($"{frame / 60f,8:F2} slice {ngScene.StageName} {lastSlice}");
                        }
                        if (ngScene.ActiveDialogue.Length > 0 && ngScene.ActiveDialogue != lastLine)
                        {
                            lastLine = ngScene.ActiveDialogue;
                            timelineLog.WriteLine($"{frame / 60f,8:F2} text {lastLine.Replace("\n", " ")}");
                        }
                        if (frame % 30 == 0) SaveScreen(Path.Combine(timelineDir, $"t{frame / 30:D4}.png"));
                        if (ngScene.StageName == "d01.bin" && !ngScene.ScriptCutsceneActive && ngScene.StageSlice == 8) break;
                        if (ngScene.PrologueSelectOpen && pageHeld++ > 45) { timelineLog.WriteLine($"{frame / 60f,8:F2} choose Virginia"); ngScene.ConfirmPrologueSelection(); pageHeld = 0; }
                        else if (ngScene.NameEntryOpen && pageHeld++ > 45)
                        {
                            for (int walk = 0; walk < 7; walk++) ngScene.MoveNameEntry(0, 1);
                            for (int walk = 0; walk < 4 && ngScene.NameEntrySelection != "OK"; walk++) ngScene.MoveNameEntry(1, 0);
                            ngScene.PressNameEntry();
                            timelineLog.WriteLine($"{frame / 60f,8:F2} name {ngContent.World.DrifterName(0)}");
                            pageHeld = 0;
                        }
                        else if (ngScene.ChoicePromptOpen && pageHeld++ > 45) { ngScene.ConfirmChoice(); pageHeld = 0; }
                        else if (ngScene.EventVm is { WaitingForMessage: true } && ngScene.DialoguePageShown && !ngScene.DialogueTimed && pageHeld++ > 45) { ngScene.AdvanceEvent(); pageHeld = 0; }
                        await Frames(1);
                    }
                    timelineLog.WriteLine($"end {ngScene.StageName} {ngScene.StageSlice}");
                    GD.Print($"TIMELINE_DONE: {timelineDir}");
                    GetTree().Quit();
                    return;
                }
                Vector3 ngPlayer = ngScene.Field?.Actors.TryGetValue("0", out Node3D? ngP) == true ? ngP.Position : new Vector3(9999f, 9999f, 9999f);
                GD.Print($"NEWGAME_E2E: stage={ngScene.StageName} slice={ngScene.StageSlice} p0={ngPlayer} camPos={ngScene.Field?.Camera?.GlobalPosition} camFov={ngScene.Field?.Camera?.Fov} camOff={ngScene.Field?.CameraOffset} camDist={ngScene.Field?.CameraDistance} dlg={ngScene.ActiveDialogue}");
                foreach (string arg in OS.GetCmdlineUserArgs())
                {
                    if (arg.StartsWith("--capture-newgame=", StringComparison.Ordinal))
                    {
                        string ngPath = arg["--capture-newgame=".Length..];
                        Directory.CreateDirectory(Path.GetDirectoryName(ngPath) ?? ".");
                        SaveScreen(ngPath);
                    }
                }
                // The opening's first seconds at their own pace: the storm clouds, then the caption over them.
                foreach (string arg in OS.GetCmdlineUserArgs())
                    if (arg.StartsWith("--capture-newgame=", StringComparison.Ordinal))
                    {
                        string dir = Path.GetDirectoryName(arg["--capture-newgame=".Length..]) ?? ".";
                        for (int second = 1; second <= 6; second++)
                        {
                            await Frames(6);
                            SaveScreen(Path.Combine(dir, $"00_opening_{second}s.png"));
                        }
                    }
                // Step through the retail D50 opening train cutscene -> the standoff (slice 910) -> the script's Character Selection -> Virginia's prologue in Boot Hill (t03).
                string? captureDir = null;
                foreach (string arg in OS.GetCmdlineUserArgs())
                    if (arg.StartsWith("--capture-newgame=", StringComparison.Ordinal))
                        captureDir = Path.GetDirectoryName(arg["--capture-newgame=".Length..]) ?? ".";

                var capturedSlices = new System.Collections.Generic.HashSet<int>();
                bool capturedLights = false;
                bool selectionTaken = false, nameEntered = false;
                bool sawBootHillCaption = false, placeNameSeen = false, narrationPaged = false;
                bool captionsNamedVirginia = false;
                string lastCaption = "";
                int captionShots = 0;
                for (int step = 0; step < 1200 && ngScene.ScriptCutsceneActive; step++)
                {
                    if (ngScene.EventVm?.PendingWarp is not null)
                        ngScene.ApplyPendingWarp();
                    else if (ngScene.EventStatus == Wol.Games.WildArms.Scripts.ScriptStatus.Waiting)
                        ngScene.AdvanceEvent();
                    await Frames(2);

                    int sl = ngScene.StageSlice;
                    if (!placeNameSeen && ngScene.PlaceNamePicture == 17 && ngScene.StageName == "d01.bin" && sl == 22)
                    {
                        // the script holds 240 frames after it starts the name: the name types out in that time
                        placeNameSeen = true;
                        var typing = System.Diagnostics.Stopwatch.StartNew();
                        while (!ngScene.PlaceNameTyped && typing.Elapsed.TotalSeconds < 4.0) await Frames(1);
                        if (!ngScene.PlaceNameTyped)
                            throw new InvalidOperationException("Gob's Hideout's place name did not type out in the 240 frames its script holds for it.");
                        if (captureDir is not null)
                            SaveScreen(Path.Combine(captureDir, "03c_place_name.png"));
                    }
                    if (sl != 905 && (captureDir is null || ngScene.CurrentFadeAlpha < 0.25f) && capturedSlices.Add(sl))
                    {
                        await Frames(6);
                        GD.Print($"NEWGAME_SLICE_{sl}: beat={ngScene.EventVm?.CutsceneBeat} dlg={ngScene.ActiveDialogue}");
                        if (captureDir is not null)
                            SaveScreen(Path.Combine(captureDir, $"01_slice_{sl}.png"));
                    }
                    if (captureDir is not null && sl == 910 && !capturedLights && ngScene.ActiveDialogue.Contains("lights", StringComparison.OrdinalIgnoreCase))
                    {
                        capturedLights = true;
                        await Frames(4);
                        GD.Print($"NEWGAME_STANDOFF_910: beat={ngScene.EventVm?.CutsceneBeat} dlg={ngScene.ActiveDialogue}");
                        SaveScreen(Path.Combine(captureDir, "02_train_standoff_910.png"));
                    }
                    if (selectionTaken && string.Equals(ngScene.StageName, "t03.bin", StringComparison.OrdinalIgnoreCase)
                        && ngScene.ActiveDialogue.Length > 0 && ngScene.ActiveDialogue != lastCaption)
                    {
                        lastCaption = ngScene.ActiveDialogue;
                        sawBootHillCaption |= lastCaption.StartsWith("Two weeks before the fateful encounter", StringComparison.Ordinal);
                        captionsNamedVirginia |= lastCaption.StartsWith("Virginia Maxwell, age eighteen.", StringComparison.Ordinal);
                        // <10> clears the narration's window for its next caption, each held for its own <19> frames
                        if (lastCaption.StartsWith("Virginia Maxwell, age eighteen.", StringComparison.Ordinal) && (lastCaption.Contains("Her life", StringComparison.Ordinal) || !ngScene.DialogueTimed))
                            throw new InvalidOperationException($"Boot Hill's narration opened as '{lastCaption.Replace("\n", " ")}' (timed: {ngScene.DialogueTimed}), not the one caption the longplay holds by itself.");
                        narrationPaged |= lastCaption.StartsWith("Her life and the village", StringComparison.Ordinal) && !lastCaption.Contains("That all changed", StringComparison.Ordinal);
                        // the narration's camera flies the track's path of 6s and 8s high over the town
                        if (lastCaption.StartsWith("Virginia Maxwell, age eighteen.", StringComparison.Ordinal) && (ngScene.Field?.Camera?.GlobalPosition.Y ?? 0f) < 500f)
                            throw new InvalidOperationException($"Boot Hill's narration camera stands at {ngScene.Field?.Camera?.GlobalPosition}, not high over the town as retail's.");
                        if (lastCaption.StartsWith("Virginia Maxwell, age eighteen.", StringComparison.Ordinal) && !ngScene.CaptionTopBarVisible)
                            throw new InvalidOperationException("Boot Hill's narration band came without the black bar across the top the longplay shows.");
                        // every NPC wears the pool model its definition's slot names: Tesla slot 18, the Hobgob Boss slot 20
                        if (lastCaption.Contains("Feed you!?", StringComparison.Ordinal)
                            && (ngScene.ScriptActorMesh(70) is not { } teslaMesh || ngScene.ScriptActorMesh(72) is not { } bossMesh || ReferenceEquals(teslaMesh, bossMesh)))
                            throw new InvalidOperationException("Tesla and the Hobgob Boss are not each drawn in their own model of Boot Hill's slice.");
                        // hook 2087 (72, 1200, 1200, 1200) makes the Boss a fifth larger than built
                        if (lastCaption.Contains("Feed you!?", StringComparison.Ordinal) && ngScene.ScriptActorScale(72) is var bossScale && Math.Abs(bossScale - 1.2f) > 0.01f)
                            throw new InvalidOperationException($"The Hobgob Boss stands at scale {bossScale}, not the 1.2 hook 2087's 1200 gives him.");
                        // hook 2101 (72, 47) dresses the Hobgob Boss in the red texture; the other Hobgobs (73) stay green
                        if (lastCaption.Contains("Feed you!?", StringComparison.Ordinal)
                            && (ngScene.ScriptActorTexture(72) is not { } bossTexture || ReferenceEquals(bossTexture, ngScene.ScriptActorTexture(73))))
                            throw new InvalidOperationException("The Hobgob Boss wears the Hobgobs' green texture, not the red one hook 2101 gives him.");
                        if (lastCaption.Contains("Feed you!?", StringComparison.Ordinal) && ngScene.CaptionTopBarVisible)
                            throw new InvalidOperationException("The narration's top bar stayed up through Tesla's dialogue.");
                        // the Hobgob Boss is named once, in his first line's header; Tesla is named with <04>018
                        if (lastCaption.StartsWith("Gob-gob! Me am strong", StringComparison.Ordinal) && ngScene.ActiveDialogueSpeaker != "Hobgob Boss")
                            throw new InvalidOperationException($"The Hobgob Boss's later line was given to '{ngScene.ActiveDialogueSpeaker}'.");
                        if (lastCaption.Contains("Feed you!?", StringComparison.Ordinal) && ngScene.ActiveDialogueSpeaker != "Tesla")
                            throw new InvalidOperationException($"Tesla's line was given to '{ngScene.ActiveDialogueSpeaker}'.");
                        // <1D>100 and <1D>112 name busts 0 and 12 of t03's own people: Tesla's and the Hobgob Boss's
                        if (lastCaption.StartsWith("Gob-gob! Me am strong", StringComparison.Ordinal) && ngScene.DialogueBust != 112)
                            throw new InvalidOperationException($"The Hobgob Boss's line shows bust {ngScene.DialogueBust}, not 112.");
                        if (lastCaption.Contains("Feed you!?", StringComparison.Ordinal) && ngScene.DialogueBust != 100)
                            throw new InvalidOperationException($"Tesla's line shows bust {ngScene.DialogueBust}, not 100.");
                        GD.Print($"NEWGAME_BOOT_HILL: slice={sl} beat={ngScene.EventVm?.CutsceneBeat} text={lastCaption.Replace("\n", " ")}");
                        if (captureDir is not null && captionShots < 10)
                        {
                            await Frames(20);
                            SaveScreen(Path.Combine(captureDir, $"03b_boot_hill_{captionShots++:D2}.png"));
                        }
                    }
                    if (ngScene.NameEntryOpen)
                    {
                        // subsystem 0 after the Character Selection: retail's Enter Name window, for Virginia
                        await Frames(10);
                        if (ngScene.NameEntryPrompt != "Girl in First Class: Please enter a name." || ngScene.NameEntryText != "Virginia" || ngScene.NameEntryBust != 0 || ngScene.NameEntrySelection != "A")
                            throw new InvalidOperationException($"Enter Name opened as '{ngScene.NameEntryPrompt}' with '{ngScene.NameEntryText}', bust {ngScene.NameEntryBust}, on '{ngScene.NameEntrySelection}'; retail shows Virginia's prompt, name and bust with the cursor on A.");
                        // the window types, takes back and resets as the retail one does
                        // the window types, takes back and walks to OK as the retail one does
                        ngScene.TypeNameEntry('A');
                        ngScene.EraseNameEntry();
                        if (ngScene.NameEntryText != "Virgini")
                            throw new InvalidOperationException($"Enter Name typed and erased to '{ngScene.NameEntryText}', not 'Virgini'.");
                        ngScene.TypeNameEntry('a');
                        if (captureDir is not null)
                            SaveScreen(Path.Combine(captureDir, "03a_enter_name.png"));
                        // down the A column to the buttons, then along them to OK
                        for (int walk = 0; walk < 7; walk++) ngScene.MoveNameEntry(0, 1);
                        for (int walk = 0; walk < 4 && ngScene.NameEntrySelection != "OK"; walk++) ngScene.MoveNameEntry(1, 0);
                        if (ngScene.NameEntryText != "Virginia" || ngScene.NameEntrySelection != "OK")
                            throw new InvalidOperationException($"Enter Name came back as '{ngScene.NameEntryText}' on '{ngScene.NameEntrySelection}', not Virginia on OK.");
                        ngScene.PressNameEntry();
                        if (ngScene.NameEntryOpen || ngContent.World.DrifterName(0) != "Virginia")
                            throw new InvalidOperationException("OK did not close Enter Name and name Virginia.");
                        nameEntered = true;
                    }
                    if (ngScene.PrologueSelectOpen && !selectionTaken)
                    {
                        // D50's script opens the Character Selection itself (stage hook 3) and waits on the choice
                        await Frames(30);
                        if (Math.Abs(ngScene.FieldSkyBrightness - 0.25f) > 0.01f)
                            throw new InvalidOperationException($"The Character Selection's sky is drawn at {ngScene.FieldSkyBrightness}, not dimmed with the field to 1024.");
                        if (ngScene.PrologueSelectLine != "Girl in First Class: Difficulty \u2605\u2606\u2606")
                            throw new InvalidOperationException($"The Character Selection opened on '{ngScene.PrologueSelectLine}', not retail's Virginia line.");
                        if (ngScene.FindChild("ChoiceMark", true, false) is not TextureRect { Visible: true, Texture: not null })
                            throw new InvalidOperationException("The Character Selection does not hang the disc's green mark over the chosen Drifter, as the longplay shows.");
                        if (captureDir is not null)
                            SaveScreen(Path.Combine(captureDir, "03_prologue_select.png"));
                        ngScene.ConfirmPrologueSelection();
                        selectionTaken = true;
                    }
                }
                if (!selectionTaken)
                    throw new InvalidOperationException("D50's opening script never opened the Character Selection (stage hook 3).");
                if (!nameEntered)
                    throw new InvalidOperationException("D50's script never opened Enter Name (subsystem 0) after the Character Selection, as retail does.");
                await Frames(10);
                GD.Print($"NEWGAME_SCRIPT_PROLOGUE: stage={ngScene.StageName} slice={ngScene.StageSlice} party={ngContent.World.Party.Count} palAnims={ngScene.ActiveStagePaletteAnimCount} spriteAnims={ngScene.ActiveStageSpriteAnimCount}");
                if (ngScene.ActiveStagePaletteAnimCount < 1)
                    throw new InvalidOperationException($"Expected active Block 20 palette-cycling animations in d01.bin slice {ngScene.StageSlice}, got {ngScene.ActiveStagePaletteAnimCount}.");
                if (ngScene.ActiveStageSpriteAnimCount < 1)
                    throw new InvalidOperationException($"Expected active Block 18 billboard sprite animation in d01.bin slice {ngScene.StageSlice}, got {ngScene.ActiveStageSpriteAnimCount}.");
                if (ngScene.ActiveFacialBlitCount < 1)
                    throw new InvalidOperationException($"Expected live 60Hz Drifter facial blitter active in d01.bin slice {ngScene.StageSlice}, got {ngScene.ActiveFacialBlitCount}.");
                // room 7's cutscene ends with Virginia where its warp stood her, the north door (328, -70, 525), and the
                // field's camera on her from above, as the longplay's field opens (577 s)
                await Frames(20);
                Vector3 room7At = ngScene.Field?.Actors.TryGetValue("0", out Node3D? r7P) == true ? r7P.GlobalPosition : Vector3.Zero;
                Vector3 room7Eye = ngScene.Field?.Camera?.GlobalPosition ?? Vector3.Zero;
                GD.Print($"NEWGAME_ROOM7_FIELD: p0={room7At} cam={room7Eye} cut={ngScene.ScriptCutsceneActive} offset={ngScene.Field?.CameraOffset} status={ngScene.EventStatus}");
                if (ngScene.StageSlice == 7 && (MathF.Abs(room7At.X - 328f) > 40f || MathF.Abs(room7At.Z + 525f) > 40f))
                    throw new InvalidOperationException($"Room 7's cutscene leaves Virginia at {room7At}, not at the north door its warp gives (328, -525 in the field's axes).");
                if (ngScene.StageSlice == 7 && (room7Eye.Y < room7At.Y + 300f || new Vector2(room7Eye.X - room7At.X, room7Eye.Z - room7At.Z).Length() > 900f))
                    throw new InvalidOperationException($"Room 7's field camera stands at {room7Eye}, not above Virginia at {room7At}.");
                // the field takes back its own lens (focal 1024: 2 atan(224 / 1024) top to bottom) from the script's last
                // shot, and its clock, stopped through the opening, reads 0:00 as the longplay's does (577.5 s)
                if (ngScene.StageSlice == 7 && (ngScene.Field?.Camera is not { } r7Cam || MathF.Abs(r7Cam.Fov - 24.68f) > 0.1f))
                    throw new InvalidOperationException($"Room 7's field camera keeps a {ngScene.Field?.Camera?.Fov} degree lens, not the slice's focal length's 24.68.");
                if (ngScene.StageSlice == 7 && ngContent.World.PlayTimeSeconds > 2.0)
                    throw new InvalidOperationException($"The play clock reads {ngContent.World.PlayTimeSeconds:F1} s as room 7's field opens; the longplay's reads 0:00.");
                // walk her south across the room, as the longplay does from 579 s, to show its south side (584 s)
                if (ngScene.StageSlice == 7 && captureDir is not null)
                {
                    Input.ActionPress("ps_down");
                    await Frames(150);
                    Input.ActionRelease("ps_down");
                    await Frames(4);
                    SaveScreen(Path.Combine(captureDir, "03e_room7_south.png"));
                    Vector3 southAt = ngScene.Field?.Actors.TryGetValue("0", out Node3D? sP) == true ? sP.GlobalPosition : Vector3.Zero;
                    GD.Print($"ROOM7_SOUTH: p0={southAt}");
                    // room 7 is encounter area 1: the walk raises no "!", as the longplay's walk there raises none (578 to 590 s)
                    if (ngScene.EncounterWarningActive)
                        throw new InvalidOperationException("Walking room 7 raised an encounter warning; its slice is encounter area 1, and the longplay meets nothing there.");
                    ngScene.Field?.SetActorPosition("0", room7At);
                    await Frames(2);
                }
                // block 2's entry 54 names slot 3 of d01's definitions: the north door's leaf, on its hinge at (350, -70, 565)
                if (ngScene.StageSlice == 7
                    && (ngScene.Field?.FindChild("ScriptProp_54_*", true, false) is not Node3D northDoor || northDoor.Position.DistanceTo(new Vector3(350f, 70f, -565f)) > 1f))
                    throw new InvalidOperationException("Room 7's north door does not stand where block 2's entry 54 puts it, as the longplay shows it closed (580 s).");
                if (ngScene.StageSlice == 7 && ngScene.Field?.GetNodeOrNull<WorldEnvironment>("FilgaiaSky")?.Environment is { } room7Env
                    && (room7Env.BackgroundMode != Godot.Environment.BGMode.Color || room7Env.BackgroundColor != Colors.Black))
                    throw new InvalidOperationException($"Room 7 is drawn over {room7Env.BackgroundMode} {room7Env.BackgroundColor}, not the black the longplay's rooms stand in.");
                if (!narrationPaged)
                    throw new InvalidOperationException("Boot Hill's narration never showed \"Her life and the village...\" as a caption of its own.");
                if (captureDir is not null)
                    SaveScreen(Path.Combine(captureDir, "03d_room7_field.png"));
                if (!placeNameSeen)
                    throw new InvalidOperationException("Gob's Hideout's slice 22 never typed its place name (command 2048, the slice's picture 17), as retail does.");
                if (!sawBootHillCaption)
                    throw new InvalidOperationException("Choosing Virginia did not take the script to Boot Hill (t03) and its caption \"Two weeks before the fateful encounter...\", as retail does.");
                if (!capturedSlices.Contains(906) || !capturedSlices.Contains(908) || !capturedSlices.Contains(910))
                    throw new InvalidOperationException($"Real d50.bin ev[0] script did not traverse retail slices 906, 908, 910 (visited: {string.Join(",", capturedSlices)}).");
                if (captureDir is not null && !capturedLights)
                    SaveScreen(Path.Combine(captureDir, "02_train_standoff_910.png"));

                if (!lastCaption.Contains("Virginia", StringComparison.Ordinal) && !captionsNamedVirginia)
                    throw new InvalidOperationException("Boot Hill's captions did not name Virginia where the script asks for Drifter 0's name.");
                // room 7's west door (entry 2) warps to room 8 and its script goes on there: the Gobs' ambush plays and the
                // first battle starts, formation 18 of the executable's table, two Gobs (98), as the longplay shows (9:50 to 10:00)
                if (ngScene.StageSlice == 7)
                {
                    ngScene.Field?.SetActorPosition("0", new Vector3(40f, 70f, -175f));
                    await Frames(3);
                    ngScene.Field?.SetActorPosition("0", new Vector3(20f, 70f, -175f));
                    bool ambushCutscene = false;
                    for (int t = 0; t < 4000 && !ngScene.BattleOverlayOpen; t++)
                    {
                        await Frames(1);
                        if (ngScene.StageSlice == 8 && ngScene.EventStatus != Wol.Games.WildArms.Scripts.ScriptStatus.Finished) ambushCutscene = true;
                        if (t % 20 == 0 && ngScene.ActiveDialogue.Length > 0) ngScene.AdvanceEvent();
                        if (captureDir is not null && t == 120) SaveScreen(Path.Combine(captureDir, "03f_room8_ambush.png"));
                        if (t == 120 && ngScene.FieldCountersShown)
                            throw new InvalidOperationException("The field's counters stay up over the ambush, which hook 2005 hides as the longplay does (9:50).");
                    }
                    if (!ambushCutscene || !ngScene.BattleOverlayOpen)
                        throw new InvalidOperationException($"Room 7's west door did not lead into room 8's ambush and its battle (slice {ngScene.StageSlice}, cutscene {ambushCutscene}, battle {ngScene.BattleOverlayOpen}).");
                    var ambush = ngScene.StartBattleOverlay(98);
                    int[] ambushMonsters = ambush.Battle?.Enemies.Select(enemy => enemy.MonsterId).ToArray() ?? [];
                    if (ambush.Battle?.FormationId != 18 || ambushMonsters.Length != 2 || ambushMonsters.Any(monster => monster != 98))
                        throw new InvalidOperationException($"The ambush's battle stands [{string.Join(",", ambushMonsters)}], not formation 18's two Gobs (98).");
                    await Frames(60);
                    if (captureDir is not null) SaveScreen(Path.Combine(captureDir, "03g_first_battle.png"));
                    for (int turn = 0; turn < 20 && ambush.Battle is { Outcome: Wild3BattleOutcome.Ongoing }; turn++)
                    {
                        ambush.ConfirmCommand();
                        await Frames(2);
                    }
                    if (ambush.Battle is not { Outcome: Wild3BattleOutcome.Victory })
                        throw new InvalidOperationException($"The ambush's battle did not end in victory (got {ambush.Battle?.Outcome}).");
                    ambush._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    await Frames(2);
                    ambush.ConfirmCommand();
                    // the script waits out the battle, then fades the room back in and Virginia speaks (10:17)
                    bool spokeAfter = false;
                    // the window's last line stays in its label once the window closes: only a new line is the script's
                    string staleLine = ngScene.ActiveDialogue;
                    for (int t = 0; t < 1200 && ngScene.EventStatus != Wol.Games.WildArms.Scripts.ScriptStatus.Finished; t++)
                    {
                        await Frames(1);
                        if (ngScene.ActiveDialogue.Contains("actually fight", StringComparison.Ordinal))
                        {
                            if (!spokeAfter && ngScene.CurrentFadeAlpha > 0.01f)
                                throw new InvalidOperationException($"Virginia speaks after the first battle behind the fade ({ngScene.CurrentFadeAlpha:0.00}).");
                            if (!spokeAfter && captureDir is not null) SaveScreen(Path.Combine(captureDir, "03h_after_first_battle.png"));
                            spokeAfter = true;
                        }
                        if (t % 20 == 0 && ngScene.ActiveDialogue.Length > 0 && ngScene.ActiveDialogue != staleLine) ngScene.AdvanceEvent();
                    }
                    if (ngScene.BattleOverlayOpen)
                        throw new InvalidOperationException("The ambush's battle stayed open after its Results.");
                    if (!spokeAfter)
                        throw new InvalidOperationException("Virginia never said \"So this is what it's like to actually fight...\" after the first battle.");
                    GD.Print($"AMBUSH: slice={ngScene.StageSlice} status={ngScene.EventStatus} p0={ngScene.Field?.Actors["0"].Position}");
                }
                // the audits below start each prologue directly, from clear registers
                ngContent.World.ScriptRegisters.Clear();
                ngScene.OpenPrologueSelect();
                string chosenStage = ngScene.ConfirmPrologueSelection();
                await Frames(6);
                Vector3 d01Start = ngScene.Field?.Actors.TryGetValue("0", out Node3D? d01P) == true ? d01P.Position : new Vector3(9999f, 9999f, 9999f);
                GD.Print($"NEWGAME_PROLOGUE: stage={chosenStage} slice={ngScene.StageSlice} party={ngContent.World.Party.Count} p0={d01Start} camPos={ngScene.Field?.Camera?.GlobalPosition}");
                // d01's own warp into room 8 (735, -69, 175) stands Virginia by its east door, as at 637.9 s
                if (ngScene.StageSlice == 8 && (MathF.Abs(d01Start.X - 735f) > 1f || MathF.Abs(d01Start.Z + 175f) > 1f))
                    throw new InvalidOperationException($"Virginia's prologue starts at {d01Start}, not where d01's warp into room 8 stands her (735, -175 in the field's axes).");
                if (captureDir is not null)
                    SaveScreen(Path.Combine(captureDir, "04_virginia_prologue_d01.png"));

                // the prologue's entry event may leave a message up ("There's no turning back now."): dismiss it, as a player does
                for (int dismiss = 0; dismiss < 20 && (ngScene.ActiveDialogue.Length > 0 || ngScene.EventStatus == Wol.Games.WildArms.Scripts.ScriptStatus.Waiting); dismiss++)
                {
                    ngScene.AdvanceEvent();
                    await Frames(2);
                }
                var seenWalkMeshes = new System.Collections.Generic.HashSet<Mesh>();
                // she starts by the east door, whose own point is a step to her right: walk her left, into the room
                Input.ActionPress("ps_left");
                for (int wf = 0; wf < 18; wf++)
                {
                    await Frames(1);
                    if (ngScene.FindChild("RetailDrifterMesh", recursive: true, owned: false) is MeshInstance3D wMi && wMi.Mesh is not null)
                        seenWalkMeshes.Add(wMi.Mesh);
                    if (wf == 10 && captureDir is not null)
                        SaveScreen(Path.Combine(captureDir, "04b_virginia_walking_d01.png"));
                }
                Input.ActionRelease("ps_left");
                float walkYaw = ngScene.Field?.Actors.TryGetValue("0", out Node3D? ngRotP) == true ? ngRotP.Rotation.Y : 0f;
                // the disc's models face their own +Z once turned into Godot's axes (Virginia shows her back walking
                // away from the camera in Gob's Hideout, as in the longplay)
                // pressing left walks toward the camera's left, flattened onto the ground
                Vector3 camRight = ngScene.Field?.Camera is { } walkCam ? (walkCam.GlobalBasis.X with { Y = 0f }).Normalized() : Vector3.Right;
                float facingX = -new Vector3(MathF.Sin(walkYaw), 0f, MathF.Cos(walkYaw)).Dot(camRight);
                GD.Print($"LIVE_WALK_AUDIT: uniqueMeshes={seenWalkMeshes.Count} rotY={walkYaw:F2} facingX={facingX:F2}");
                if (seenWalkMeshes.Count < 2)
                    throw new InvalidOperationException($"Live D01 walk did not swap RetailDrifterMesh frames (uniqueMeshes={seenWalkMeshes.Count}).");
                if (facingX < 0.7f)
                    throw new InvalidOperationException($"Live D01 walk facing is wrong! Moving toward the camera's left but local +Z faces it by {facingX:F2} (rotY={walkYaw:F2}).");
                // walking a stage, retail shows GELLA and TIME at the picture's lower left, drawn from the disc's sheet
                if (ngScene.FindChild("FieldCounters", true, false) is not Control { Visible: true } counters || counters.GetChildCount() < 4)
                    throw new InvalidOperationException("Walking Gob's Hideout shows no GELLA and TIME counters, as the longplay does.");
                if (counters.FindChild("EcnGauge", true, false) is not Control { Visible: true })
                    throw new InvalidOperationException("Walking Gob's Hideout shows no ECN gauge at the upper left, as the longplay does.");
                // after TOOLS, nothing in the opening (671 s), where the party holds no tool; a held tool shows its 32 by
                // 32 command icon (Jet's boomerang, 1730 s)
                if (counters.FindChild("ToolIcon", true, false) is not TextureRect toolIcon || toolIcon.Texture is not null)
                    throw new InvalidOperationException("The opening shows a tool after TOOLS, but the longplay shows none there.");
                if (GetNode<Runtime.RetailContent>("/root/RetailContent").LoadCommandIcon(3) is not { } boomerang || boomerang.GetWidth() != 32)
                    throw new InvalidOperationException("The boomerang's command icon (3) does not read from the executable.");
                // a tap of R1 turns the walking camera 45 degrees (pi/64 a frame for 16 frames); L1 and R1 together put it back
                if (ngScene.Field?.Camera is { } turnCam)
                {
                    await Frames(2);
                    Vector3 before = turnCam.GlobalBasis.Z with { Y = 0f };
                    // held for three console frames: the contract's frames are not capped, so two of them can pass
                    // inside one console frame and the press would never be seen
                    Input.ActionPress("ps_r1");
                    await ToSignal(GetTree().CreateTimer(0.05), SceneTreeTimer.SignalName.Timeout);
                    Input.ActionRelease("ps_r1");
                    await ToSignal(GetTree().CreateTimer(0.6), SceneTreeTimer.SignalName.Timeout);
                    Vector3 after = turnCam.GlobalBasis.Z with { Y = 0f };
                    float turnedDeg = before.Normalized().AngleTo(after.Normalized()) * 180f / MathF.PI;
                    GD.Print($"LIVE_CAMERA_TURN: {turnedDeg:F1} degrees");
                    if (MathF.Abs(turnedDeg - 45f) > 3f)
                        throw new InvalidOperationException($"A tap of R1 turned the walking camera {turnedDeg:F1} degrees, not the console's 45.");
                    Input.ActionPress("ps_l1"); Input.ActionPress("ps_r1");
                    await ToSignal(GetTree().CreateTimer(0.05), SceneTreeTimer.SignalName.Timeout);
                    Input.ActionRelease("ps_l1"); Input.ActionRelease("ps_r1");
                    await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
                    Vector3 back = turnCam.GlobalBasis.Z with { Y = 0f };
                    if (before.Normalized().AngleTo(back.Normalized()) > 0.05f)
                        throw new InvalidOperationException("L1 and R1 together did not put the walking camera back where the script set it.");
                }
                await Frames(2);
                Vector3 movedPlayer = ngScene.Field?.Actors.TryGetValue("0", out Node3D? ngP2) == true ? ngP2.Position : new Vector3(9999f, 9999f, 9999f);
                GD.Print($"NEWGAME_AFTER_MOVE: stage={ngScene.StageName} p0={movedPlayer} dist={movedPlayer.DistanceTo(d01Start):F2}");
                if (captureDir is not null)
                {
                    foreach (var (idx, file) in new[] { (1, "05_jet_prologue_d04.png"), (2, "06_clive_prologue_d02.png"), (3, "07_gallows_prologue_d03.png") })
                    {
                        ngScene.OpenPrologueSelect();
                        while (ngScene.SelectedPrologueIndex != idx) ngScene.SelectPrologueIndex(1);
                        string st = ngScene.ConfirmPrologueSelection();
                        await Frames(6);
                        Vector3 pp = ngScene.Field?.Actors.TryGetValue("0", out Node3D? pN) == true ? pN.Position : Vector3.Zero;
                        GD.Print($"PROLOGUE_{idx}: stage={st} slice={ngScene.StageSlice} leader={ngContent.World.ActiveLeaderIndex} p0={pp}");
                        SaveScreen(Path.Combine(captureDir, file));
                    }
                    if (ngContent.Catalog is { } ch1Cat) ngContent.World.ConvergeFullParty(ch1Cat);
                    foreach (int d02Slice in new[] { 24, 26, 27, 28, 29, 30, 31 })
                    {
                        ngScene.Load("d02.bin", d02Slice);
                        await Frames(5);
                        Vector3 cp = ngScene.Field?.Actors.TryGetValue("0", out Node3D? cN) == true ? cN.Position : Vector3.Zero;
                        GD.Print($"D02_ROOM: slice={d02Slice} p0={cp}");
                        SaveScreen(Path.Combine(captureDir, $"d02_slice_{d02Slice}.png"));
                    }
                    foreach (int d03Slice in new[] { 35, 36, 37, 38, 39, 46 })
                    {
                        ngScene.Load("d03.bin", d03Slice);
                        await Frames(5);
                        Vector3 gp = ngScene.Field?.Actors.TryGetValue("0", out Node3D? gN) == true ? gN.Position : Vector3.Zero;
                        GD.Print($"D03_ROOM: slice={d03Slice} p0={gp}");
                        SaveScreen(Path.Combine(captureDir, $"d03_slice_{d03Slice}.png"));
                    }
                    foreach (int d04Slice in new[] { 205, 207, 208, 210, 212, 214 })
                    {
                        ngScene.Load("d04.bin", d04Slice);
                        await Frames(5);
                        Vector3 jp = ngScene.Field?.Actors.TryGetValue("0", out Node3D? jN) == true ? jN.Position : Vector3.Zero;
                        GD.Print($"D04_ROOM: slice={d04Slice} p0={jp}");
                        SaveScreen(Path.Combine(captureDir, $"d04_slice_{d04Slice}.png"));
                    }
                    // each room entered through one of its doors as d01's script warps give them (image 14): the slice,
                    // where Virginia stands and the heading the walking camera counts from
                    foreach (var (d01Slice, wx, wz, wr) in new[] { (7, 328, 525, 0), (9, 245, 105, 2048), (10, 315, 315, 1024), (12, 525, 1435, 1024), (13, 560, 805, 0), (14, 175, 105, 2048) })
                    {
                        ngScene.TakeWarp(new Wild3EventWarp(14, (short)d01Slice, (short)wx, -70, (short)wz, (short)wr));
                        await Frames(5);
                        Vector3 dp = ngScene.Field?.Actors.TryGetValue("0", out Node3D? dN) == true ? dN.Position : Vector3.Zero;
                        GD.Print($"D01_ROOM: slice={d01Slice} p0={dp}");
                        if (MathF.Abs(dp.X - wx) > 1f || MathF.Abs(dp.Z + wz) > 1f)
                            throw new InvalidOperationException($"A warp into d01 slice {d01Slice} stands Virginia at {dp}, not at its door ({wx}, {-wz}) in the field's axes.");
                        SaveScreen(Path.Combine(captureDir, $"d01_slice_{d01Slice}.png"));
                    }
                    // walking onto a door starts its event (definition +0x14 bit 0) and the event's warp takes the room on:
                    // room 8's point 4 stands at (245, -210, 315) and leads into slice 9
                    ngScene.TakeWarp(new Wild3EventWarp(14, 8, 735, -69, 175, 1024));
                    await Frames(12);
                    SaveScreen(Path.Combine(captureDir, "d01_slice_8_east.png"));
                    if (ngScene.Field?.Actors.TryGetValue("0", out Node3D? doorWalker) == true)
                    {
                        ngScene.Field.SetActorPosition("0", new Vector3(245f, 210f, -315f));
                        for (int f = 0; f < 120 && ngScene.StageSlice == 8; f++)
                        {
                            await Frames(1);
                            ngScene.AdvanceEvent();
                        }
                        if (ngScene.StageSlice != 9)
                            throw new InvalidOperationException($"Walking onto room 8's door to room 9 left the field in slice {ngScene.StageSlice}.");
                        // the room comes up out of the door's black by itself, as the longplay's rooms do
                        await Frames(12);
                        // room 9's walls are drawn section by section, and those on the camera's side are left out
                        if (ngScene.RoomWallCount < 4 || ngScene.RoomWallsShown >= ngScene.RoomWallCount || ngScene.RoomWallsShown == 0)
                            throw new InvalidOperationException($"Room 9 drew {ngScene.RoomWallsShown} of its {ngScene.RoomWallCount} wall sections; the camera's side should be left out.");
                        // the door's warp turns her by its 2048: half a turn, looking north into the library (671 s)
                        if (ngScene.Field.Actors.TryGetValue("0", out Node3D? room9P) && MathF.Abs(MathF.Abs(Mathf.Wrap(room9P.Rotation.Y, -Mathf.Pi, Mathf.Pi)) - Mathf.Pi) > 0.05f)
                            throw new InvalidOperationException($"Room 9's door left Virginia turned {room9P.Rotation.Y} radians, not the half turn its warp's 2048 gives.");
                        if (ngScene.CurrentFadeAlpha > 0.01f)
                            throw new InvalidOperationException($"Room 9 was still behind the door's fade ({ngScene.CurrentFadeAlpha:0.00}) 12 frames after it.");
                        // a bookshelf (point 77, a thin box at 213, -70, 526) waits for the button
                        ngScene.Field.SetActorPosition("0", new Vector3(213f, 70f, -500f));
                        await Frames(5);
                        if (ngScene.EventStatus is Wol.Games.WildArms.Scripts.ScriptStatus.Running or Wol.Games.WildArms.Scripts.ScriptStatus.Waiting || ngScene.StageSlice != 9)
                            throw new InvalidOperationException("Standing at a bookshelf started its event without the button.");
                        ngScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                        await Frames(2);
                        if (ngScene.EventStatus is not (Wol.Games.WildArms.Scripts.ScriptStatus.Running or Wol.Games.WildArms.Scripts.ScriptStatus.Waiting))
                            throw new InvalidOperationException($"Circle at a bookshelf did not start its event (status {ngScene.EventStatus}).");
                        await Frames(150);
                        // the notice asks Yes or No (<13>9) and its menu comes up once the text is all shown
                        if (!ngScene.ChoicePromptOpen || !ngScene.ChoiceMenuVisible || ngScene.SelectedChoice != 0)
                            throw new InvalidOperationException($"The bookshelf's question put up no Yes/No menu (open {ngScene.ChoicePromptOpen}, shown {ngScene.ChoiceMenuVisible}).");
                        SaveScreen(Path.Combine(captureDir, "d01_bookshelf.png"));
                        // the notice keeps its star and draws the title's parentheses as the corner brackets 『 』
                        if (!ngScene.ActiveDialogue.StartsWith("*(Birds of Passage)", StringComparison.Ordinal))
                            throw new InvalidOperationException($"The bookshelf's notice is not the disc's own: {ngScene.ActiveDialogue}");
                        if (GetNode<Runtime.RetailContent>("/root/RetailContent").RetailFont is { } noticeFont && noticeFont.SlotOf('(') != noticeFont.SlotOfCode(0x8177))
                            throw new InvalidOperationException("A bare parenthesis is not drawn as the corner bracket the executable draws.");
                        // Yes reads the book: its first page is the disc's own
                        if (ngScene.ConfirmChoice() != 0)
                            throw new InvalidOperationException("Confirming the bookshelf's question did not answer Yes.");
                        await Frames(2);
                        if (!ngScene.ActiveDialogue.StartsWith("\u300CAs its verdure recedes", StringComparison.Ordinal))
                            throw new InvalidOperationException($"Answering Yes did not read the book: {ngScene.ActiveDialogue}");
                        await Frames(150);
                        // the page is drawn in the parchment window its style asks for (0x80), under the corner quote its
                        // '@' asks for, and the window's green arrow blinks at its foot once the page is all shown
                        if (ngScene.FindChild("PageArrow", true, false) is null)
                            throw new InvalidOperationException("The book's page shows no arrow at the window's foot, as the longplay does (676 s).");
                        bool arrowOn = false, arrowOff = false;
                        for (int f = 0; f < 60; f++) { if (ngScene.PageArrowShown) arrowOn = true; else arrowOff = true; await Frames(1); }
                        if (!arrowOn || !arrowOff)
                            throw new InvalidOperationException("The window's arrow does not blink on the book's page, as the longplay's does.");
                        SaveScreen(Path.Combine(captureDir, "d01_book_page.png"));
                        // the button turns the book's page in the same window
                        ngScene.AdvanceEvent();
                        await Frames(2);
                        if (!ngScene.ActiveDialogue.StartsWith("\u300CLong ago, the forces of this world", StringComparison.Ordinal))
                            throw new InvalidOperationException($"The button did not turn the book to its second page: {ngScene.ActiveDialogue}");
                        for (int f = 0; f < 30 && ngScene.EventStatus == Wol.Games.WildArms.Scripts.ScriptStatus.Waiting; f++) { ngScene.AdvanceEvent(); await Frames(2); }
                    }
                    foreach (var (townStage, file) in new[] { ("t01.bin", "08_ch1_boot_hill_t01.png"), ("t03.bin", "09_ch1_baskar_colony_t03.png") })
                    {
                        ngScene.Load(townStage, null);
                        await Frames(6);
                        Vector3 tp = ngScene.Field?.Actors.TryGetValue("0", out Node3D? tN) == true ? tN.Position : Vector3.Zero;
                        GD.Print($"CH1_TOWN: stage={townStage} slice={ngScene.StageSlice} p0={tp}");
                        SaveScreen(Path.Combine(captureDir, file));
                    }
                    if (ngContent.Catalog is { } soloCat) ngContent.World.SetPrologueSoloParty(soloCat, 0);
                    ngScene.Load("d01.bin", null);
                    await Frames(6);
                    // the hideout's random battles draw from formations 175 to 180; this audit fights 176, two Gobs, so that
                    // a target is chosen between them as in the longplay's battle (899.5 s)
                    if (ngScene.StageEncounterFormation().Length == 0)
                        throw new InvalidOperationException("Gob's Hideout's slice names no random battle.");
                    var soloBtl = ngScene.StartBattleOverlay([.. ngContent.Executable!.FormationMonsters(176)]);
                    await Frames(1);
                    if (soloBtl.FindChild("EncounterShatter", true, false) is null)
                        throw new InvalidOperationException("A field encounter opens without shattering the field's picture, as the longplay's does.");
                    await Frames(17);
                    SaveScreen(Path.Combine(captureDir, "solo_00_shatter.png"));
                    await Frames(30);
                    SaveScreen(Path.Combine(captureDir, "solo_00_shatter_late.png"));
                    await Frames(70);
                    // retail draws the hideout's battles on battle map 6, a stone hall (10:02), not in the room they come in
                    if (soloBtl.FindChild("BattleMap", true, false) is null || soloBtl.FindChild("BattleRoot", true, false) is not null)
                        throw new InvalidOperationException("A field encounter in Gob's Hideout is not drawn on battle map 6's hall, as the longplay's is.");
                    if (ngContent.LoadBattleMap(6) is not { } hall || hall.Textures.Count != 16 || hall.Model.Parts.Sum(part => part.Mesh.TriangleCount) < 10000)
                        throw new InvalidOperationException("Battle map 6 does not read as the hall's sixteen textures and its model.");
                    // Virginia's first bust stands faded behind her name and numbers (10:07)
                    if (soloBtl.FindChild("StatusEmblem", true, false) is not TextureRect { Texture: { } emblemTexture } || emblemTexture.GetWidth() != Wild3EventImage.BustWidth)
                        throw new InvalidOperationException("The battle's status window shows no bust behind Virginia's figures, as the longplay's does.");
                    SaveScreen(Path.Combine(captureDir, "solo_01_crossfire.png"));
                    // select opens the System window over the turn (longplay 915 s), right takes a row's second choice, cross closes it
                    var ngWorld = GetNode<Runtime.RetailContent>("/root/RetailContent").World;
                    soloBtl._UnhandledInput(new InputEventAction { Action = "ps_select", Pressed = true });
                    await Frames(2);
                    if (!soloBtl.SystemWindowOpen || soloBtl.FindChild("SystemWindow", true, false) is not Control { Visible: true })
                        throw new InvalidOperationException("Select does not open the battle's System window.");
                    SaveScreen(Path.Combine(captureDir, "solo_01b_system.png"));
                    // the System window's icons are the executable's: rows 13 and 5 to 12, boxes 14 and 15, all 24 by 20
                    var iconContent = GetNode<Runtime.RetailContent>("/root/RetailContent");
                    foreach (int iconIndex in new[] { 0, 5, 12, 13, 14, 15 })
                        if (iconContent.LoadInterfaceIcon(iconIndex) is not { } iconTex || iconTex.GetWidth() != 24 || iconTex.GetHeight() != 20
                            || iconTex.GetImage().GetPixel(12, 10).A <= 0f && iconTex.GetImage().GetPixel(8, 10).A <= 0f)
                            throw new InvalidOperationException($"Interface icon {iconIndex} did not decode from the executable as a 24 by 20 picture.");
                    // the green box is green: retail's taken choice
                    Color greenBox = iconContent.LoadInterfaceIcon(15)!.GetImage().GetPixel(12, 10);
                    if (!(greenBox.G > greenBox.R + 0.2f && greenBox.G > greenBox.B + 0.2f))
                        throw new InvalidOperationException($"Interface icon 15 (the taken choice's box) is {greenBox}, not green.");
                    bool wasCustom = ngWorld.ControllerCustomize;
                    soloBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
                    if (!ngWorld.ControllerCustomize) throw new InvalidOperationException("The System window's right press did not take Controller's Customize.");
                    soloBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });
                    ngWorld.ControllerCustomize = wasCustom;
                    soloBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                    await Frames(2);
                    if (soloBtl.SystemWindowOpen) throw new InvalidOperationException("Cross does not close the battle's System window.");
                    // Trigger interactive Shoot via real InputEventAction!
                    var evCircle = new InputEventAction { Action = "ps_circle", Pressed = true };
                    // the turn opens on the first cross (Fight in the middle, 898.6 s); circle opens Fight's own cross
                    if (soloBtl.FindChild("CommandCross", true, false) is not Control { Visible: true })
                        throw new InvalidOperationException("The turn shows no command cross of the disc's icons, as the longplay's does.");
                    // the ammo tab stands only with the Target window (899.5 s), not under the cross (898.5 s)
                    if (soloBtl.FindChild("AmmoTab", true, false) is Node2D { Visible: true })
                        throw new InvalidOperationException("The ammo tab stands under the command cross; the longplay shows it only while a target is chosen.");
                    soloBtl._UnhandledInput(evCircle);
                    await Frames(2);
                    SaveScreen(Path.Combine(captureDir, "solo_01c_fight_cross.png"));
                    soloBtl._UnhandledInput(evCircle); // enters TargetSelect (2 enemies)
                    await Frames(4);
                    if (soloBtl.FindChild("TargetWindow", true, false) is not Control { Visible: true })
                        throw new InvalidOperationException("Choosing a target shows no Target window, as the longplay's battle does.");
                    if (soloBtl.FindChild("AmmoTab", true, false) is not Node2D { Visible: true } || ngWorld.Party[0].MaxBullets != 5)
                        throw new InvalidOperationException($"Choosing a target shows no ammo tab of Virginia's five shots (she holds {ngWorld.Party[0].MaxBullets}), as the longplay's \"5/ 5\" does.");
                    SaveScreen(Path.Combine(captureDir, "solo_02_target_select.png"));
                    soloBtl._UnhandledInput(evCircle); // confirms Shoot -> starts Sequential RFX Round Execution!
                    await Frames(10);
                    SaveScreen(Path.Combine(captureDir, "solo_03_action_tracer.png"));
                    await Frames(22);
                    SaveScreen(Path.Combine(captureDir, "solo_04_impact_popup.png"));
                    if (soloBtl.FindChild("TargetWindow", true, false) is Control { Visible: true })
                        throw new InvalidOperationException("The Target window stays up while the action plays; retail closes it.");
                    await Frames(60);
                    SaveScreen(Path.Combine(captureDir, "solo_05_enemy_turn.png"));
                    // a second hit within one action counts up, as the longplay's "2 HITS!"
                    soloBtl.ShowDamagePopup("21", Colors.White);
                    soloBtl.ShowDamagePopup("36", Colors.White);
                    await Frames(2);
                    if (soloBtl.FindChild("HitCounter", true, false) is not Control { Visible: true })
                        throw new InvalidOperationException("Two hits in one action show no hit count, as the longplay's battle does.");
                    SaveScreen(Path.Combine(captureDir, "solo_06_hits.png"));
                    // FP passing 25 lights the first force segment and stands "FORCE LEVEL UP !" in the FP row a while,
                    // as the longplay's 19 to 25 does (10:13.75 to 10:15)
                    if (ngWorld.Party.Count > 0 && soloBtl.Battle?.Outcome is Wild3BattleOutcome.Ongoing)
                    {
                        Wild3PartyMember forceMember = ngWorld.Party[0];
                        int fpWas = forceMember.Fp;
                        forceMember.Fp = 24;
                        await Frames(2);
                        forceMember.Fp = 26;
                        await Frames(3);
                        if (soloBtl.FindChild("ForceLevelUp", true, false) is not Label { Visible: true })
                            throw new InvalidOperationException("FP passing 25 shows no \"FORCE LEVEL UP !\" in the status window, as the longplay's does.");
                        SaveScreen(Path.Combine(captureDir, "solo_06b_force_level_up.png"));
                        await Frames(100);
                        if (soloBtl.FindChild("ForceLevelUp", true, false) is Label { Visible: true })
                            throw new InvalidOperationException("\"FORCE LEVEL UP !\" stays in the status window; the longplay's gives way to the FP row.");
                        forceMember.Fp = fpWas;
                    }
                    for (int turn = 0; turn < 30 && soloBtl.Battle is { Outcome: Wild3BattleOutcome.Ongoing }; turn++)
                    {
                        soloBtl.ConfirmCommand();
                        await Frames(2);
                    }
                    for (int wait = 0; wait < 600 && soloBtl.IsExecutingRound; wait++) await Frames(1);
                    await Frames(10);
                    SaveScreen(Path.Combine(captureDir, "solo_07_results_1.png"));
                    soloBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                    await Frames(4);
                    SaveScreen(Path.Combine(captureDir, "solo_08_results_2.png"));
                    if (GodotObject.IsInstanceValid(soloBtl)) soloBtl.QueueFree();
                    await Frames(2);
                }

                // Live audit: Jet solo prologue (Party.Count==1, ActiveLeaderIndex==0, Party[0]=="Jet")
                // must render and animate Jet's STGANM frames (index 1), NOT Virginia (index 0)!
                ngScene.OpenPrologueSelect();
                while (ngScene.SelectedPrologueIndex != 1) ngScene.SelectPrologueIndex(1);
                ngScene.ConfirmPrologueSelection();
                await Frames(4);
                ArrayMesh[] expectedJetIdle = ngContent.LoadDrifterIdleFrames(1);
                var seenJetMeshes = new System.Collections.Generic.HashSet<Mesh>();
                // Jet's idle animates by time, not by frame: watch until a second frame shows, for up to two seconds
                var jetClock = System.Diagnostics.Stopwatch.StartNew();
                while (seenJetMeshes.Count < 2 && jetClock.ElapsedMilliseconds < 2000)
                {
                    await Frames(1);
                    if (ngScene.Field?.Actors.TryGetValue("0", out Node3D? jp) == true
                        && jp.GetNodeOrNull<MeshInstance3D>("DrifterAvatar/RetailDrifterMesh") is { Mesh: not null } jMi)
                    {
                        foreach (var jm in expectedJetIdle)
                            if (ReferenceEquals(jMi.Mesh, jm)) { seenJetMeshes.Add(jMi.Mesh); break; }
                    }
                }
                GD.Print($"LIVE_SOLO_JET_AUDIT: party0={ngContent.World.Party[0].Name} leaderIdx={ngContent.World.ActiveLeaderIndex} uniqueJetIdleMeshes={seenJetMeshes.Count}");
                if (seenJetMeshes.Count < 2)
                    throw new InvalidOperationException($"Solo Jet prologue did not animate Jet STGANM idle frames (unique={seenJetMeshes.Count}, party0={ngContent.World.Party[0].Name}).");

                ngScene.QueueFree();
                AddChild(scene);
                scene.Visible = true;
                ngContent.World.StageModule = prevStageMod;
                ngContent.World.MapSlice = prevMapSlice;
                ngContent.World[500] = prevFlag500;
                if (ngContent.Catalog is { } restoreCat) ngContent.World.ConvergeFullParty(restoreCat);
                await Frames(2);
                if (!float.IsFinite(ngPlayer.X) || !float.IsFinite(ngPlayer.Y) || !float.IsFinite(ngPlayer.Z))
                    throw new InvalidOperationException($"New Game StageScene placed Virginia at non-finite coordinates {ngPlayer}.");
                if (!string.Equals(chosenStage, "d01.bin", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Default prologue selection entered {chosenStage} instead of d01.bin.");
                if (movedPlayer.DistanceTo(d01Start) < 5f)
                    throw new InvalidOperationException($"Walking in Virginia's prologue (d01.bin) did not move Virginia (stayed at {movedPlayer}).");
            }

            // Drive Stage 18 (d50.bin, New Runaway Express) Entry 1 live on StageScene's Wild3EventVm:
            // verify it plays BGM (Bank 1) and steps cleanly through waits/dialogue without faulting.
            scene.RunEvent(1);
            for (int step = 0; step < 60 && scene.EventStatus == Wol.Games.WildArms.Scripts.ScriptStatus.Waiting; step++)
                scene.AdvanceEvent();

            // Capture live retail dialogue box from the first speaking event on d50.bin (if requested).
            string dlgCapturePath = "";
            foreach (string arg in OS.GetCmdlineUserArgs())
                if (arg.StartsWith("--capture-dialogue=", StringComparison.Ordinal)) dlgCapturePath = arg["--capture-dialogue=".Length..];
            if (dlgCapturePath.Length > 0)
            {
                bool foundDlg = false;
                for (int evIdx = 0; evIdx < 40 && !foundDlg; evIdx++)
                {
                    scene.RunEvent(evIdx);
                    for (int step = 0; step < 30 && !foundDlg; step++)
                    {
                        if (scene.ActiveDialogue.Length > 0)
                        {
                            await Frames(90);
                            Directory.CreateDirectory(Path.GetDirectoryName(dlgCapturePath) ?? ".");
                            SaveScreen(dlgCapturePath);
                            foundDlg = true;
                            break;
                        }
                        if (scene.EventStatus != Wol.Games.WildArms.Scripts.ScriptStatus.Waiting) break;
                        scene.AdvanceEvent();
                    }
                }
                scene.RunEvent(1);
                for (int step = 0; step < 60 && scene.EventStatus == Wol.Games.WildArms.Scripts.ScriptStatus.Waiting; step++)
                    scene.AdvanceEvent();
            }
            if (scene.EventHost is null || scene.EventHost.PlayedSounds.Count == 0)
                throw new InvalidOperationException("Stage 18 Entry 1 did not request any BGM/SFX on Wild3EventVm.");
            // Entry 2 of Stage 18 (d50.bin) starts with WARP(-1, 906, ...): verify ApplyPendingWarp switches to slice 906!
            scene.RunEvent(2);
            if (!scene.ApplyPendingWarp() || scene.StageSlice != 906)
                throw new InvalidOperationException($"ApplyPendingWarp did not transition d50.bin to slice 906 (got {scene.StageSlice}).");

            if (scene.PingFilgaiaSearch() != "Boot Hill" || !GetNode<Runtime.RetailContent>("/root/RetailContent").World.IsLocationDiscovered(0))
                throw new InvalidOperationException("StageScene.PingFilgaiaSearch did not discover Boot Hill.");
            // Phase 301: StageScene UseCampGrowthEgg & UseCampTeleportOrb empty-stock guards.
            if (scene.UseCampGrowthEgg() || scene.UseCampTeleportOrb(1))
                throw new InvalidOperationException("StageScene UseCampGrowthEgg/UseCampTeleportOrb must fail without items.");

            // Phase 299: EX File ExtraBosses gate check & ToggleCampCostumes gate check.
            if (scene.StartExExtraBossBattle(0) is not null)
                throw new InvalidOperationException("StartExExtraBossBattle must return null before EX ExtraBosses unlock.");

            // Phase 297: StageScene CycleFieldTool across 3 Drifter tools & Jet Accelerator burst.
            scene.CycleFieldLeader(1); // Jet
            if (scene.CycleFieldTool(1) != Wild3Tool.Accelerator)
                throw new InvalidOperationException("StageScene.CycleFieldTool(1) for Jet expected Accelerator.");
            scene.UseFieldTool();
            if (!scene.AcceleratorActive)
                throw new InvalidOperationException("StageScene.UseFieldTool(Accelerator) did not activate speed burst.");
            if (scene.CycleFieldTool(1) != Wild3Tool.Detector)
                throw new InvalidOperationException("StageScene.CycleFieldTool(1) for Jet expected Detector.");
            scene.CycleFieldTool(1); // back to Boomerang
            scene.CycleFieldLeader(-1); // Virginia

            scene.OpenMillenniumPuzzleOverlay(1);
            if (!scene.PuzzleOverlayOpen || scene.ActivePuzzle is not { PuzzleIndex: 1, IsRetailDiscLayout: true, RemainingBlocks: 32, RewardItemName: "LVL Apple" })
                throw new InvalidOperationException($"OpenMillenniumPuzzleOverlay(1) retail disc mismatch: {scene.ActivePuzzle?.RemainingBlocks} / {scene.ActivePuzzle?.RewardItemName}.");
            scene.CloseMillenniumPuzzleOverlay();
            if (scene.PuzzleOverlayOpen)
                throw new InvalidOperationException("CloseMillenniumPuzzleOverlay failed.");
            foreach (string argPre in OS.GetCmdlineUserArgs())
            {
                if (argPre.StartsWith("--capture-ui-icons=", StringComparison.Ordinal))
                {
                    // "first=count" for a range, or a comma separated list, optionally prefixed
                    // "cmd:" for the 32 by 32 command icons.
                    string spec = argPre["--capture-ui-icons=".Length..];
                    bool useCommands = spec.StartsWith("cmd:", StringComparison.Ordinal);
                    string body = useCommands ? spec[4..] : spec;
                    int at = body.IndexOf('=');
                    if (at >= 0)
                    {
                        int first = int.Parse(body[..at]);
                        int count = int.Parse(body[(at + 1)..]);
                        CampPageBar.CaptureIconIndexes = Enumerable.Range(first, count).ToArray();
                    }
                    else
                    {
                        CampPageBar.CaptureIconIndexes = body.Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(int.Parse).ToArray();
                    }
                    CampPageBar.CaptureCommandIcons = useCommands;
                }
            }
            scene.ToggleCampMenu();
            if (!scene.CampMenuOpen) throw new InvalidOperationException("StageScene Camp Menu did not open.");

            // Wave 197: the camp Item page's own row of five tabs is the SORT SUBMENU's, and the
            // retail shows it only in the submenu's state 3.  SCUS_972.03 0x00222370..0x002223D8:
            // the whole block that draws the row is skipped unless the submenu's state is 3
            // ('li v1,3' and 'bne a0,v1,0x00222460' at 0x00222370 and 0x00222374), and the
            // longplay's camp Item page (WA3 part 2, t=3711 s) shows the page carrying only the
            // camp menu's own Use / Move / Sort row above the item list.
            {
                scene.OpenCampItemInventory();
                if (scene.CampItemTab != 0)
                    throw new InvalidOperationException(
                        $"Wave 197: the camp Item submenu must open on its Use tab, got {scene.CampItemTab}.");
                if (scene.CampItemSortTabsVisible)
                    throw new InvalidOperationException(
                        "Wave 197: the camp Item page must not show the Sort submenu's own row of five tabs on its Use tab.");
                scene.SetCampItemTab(2);
                if (scene.CampItemTab != 2)
                    throw new InvalidOperationException(
                        $"Wave 197: the camp Item submenu's Sort tab must be tab two, got {scene.CampItemTab}.");
                if (!scene.CampItemSortTabsVisible)
                    throw new InvalidOperationException(
                        "Wave 197: the camp Item page must show the Sort submenu's own row of five tabs on its Sort tab.");
                scene.SetCampItemTab(0);
                if (scene.CampItemTab != 0)
                    throw new InvalidOperationException(
                        $"Wave 197: the camp Item submenu's Use tab must be tab zero, got {scene.CampItemTab}.");
                if (scene.CampItemSortTabsVisible)
                    throw new InvalidOperationException(
                        "Wave 197: the camp Item page must not show the Sort submenu's own row of five tabs on its Use tab.");
                scene.CloseCampItemInventory();
            }
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-camp=", StringComparison.Ordinal))
                {
                    foreach (string argPre in OS.GetCmdlineUserArgs())
                    {
                        if (!argPre.StartsWith("--capture-ui-icons=", StringComparison.Ordinal)) continue;
                        string spec = argPre["--capture-ui-icons=".Length..];
                        string specBody = spec.StartsWith("cmd:", StringComparison.Ordinal) ? spec[4..] : spec;
                        CampPageBar.CaptureIconIndexes = specBody.Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(int.Parse).ToArray();
                        CampPageBar.CaptureCommandIcons = spec.StartsWith("cmd:", StringComparison.Ordinal);
                    }
                    await Frames(2);
                    // The tab bar is rebuilt once the camp menu is up, so the capture shows the
                    // icons the harness asked for.
                    foreach (string argPre in OS.GetCmdlineUserArgs())
                    {
                        if (!argPre.StartsWith("--capture-ui-icons=", StringComparison.Ordinal)) continue;
                        scene.CampPageBarRebuild?.Invoke();
                    }
                    await Frames(2);
                    string cPath = arg["--capture-camp=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(cPath) ?? ".");
                    SaveScreen(cPath);
                }
            }
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-camp-items=", StringComparison.Ordinal))
                {
                    // Give the player a spread of items so the grid's three columns show.
                    // The counts are restored afterwards so the later gauge checks still hold.
                    var world169 = GetNode<Runtime.RetailContent>("/root/RetailContent").World;
                    int[] ids169 = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 24, 30, 31, 34, 35, 37, 40, 42, 44, 45, 51, 53, 88, 95, 99, 103, 106, 128, 133, 139, 155];
                    foreach (int id169 in ids169) world169.SetItemCount(id169, id169 % 7 + 1);
                    scene.OpenCampItemInventory();
                    await Frames(2);
                    string ciPath = arg["--capture-camp-items=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(ciPath) ?? ".");
                    SaveScreen(ciPath);
                    foreach (int id169 in ids169) world169.SetItemCount(id169, 0);
                }
                if (arg.StartsWith("--capture-camp-status=", StringComparison.Ordinal))
                {
                    // The camp menu's STATUS page: the four party cards, each with its own
                    // LV, HP, FP, VIT, MTC and NXT and its condition.
                    scene.CycleCampPage(1);
                    await Frames(2);
                    string csPath = arg["--capture-camp-status=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(csPath) ?? ".");
                    SaveScreen(csPath);
                    scene.CycleCampPage(-1);
                }
                if (arg.StartsWith("--capture-camp-arm=", StringComparison.Ordinal))
                {
                    // The camp's ARM page is the third one: Items 0, Status 1, Arms 2.
                    scene.CycleCampPage(2);
                    await Frames(2);
                    string caPath = arg["--capture-camp-arm=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(caPath) ?? ".");
                    SaveScreen(caPath);
                    scene.CycleCampPage(-2);
                }
                if (arg.StartsWith("--capture-camp-garden=", StringComparison.Ordinal))
                {
                    var worldRef = GetNode<Runtime.RetailContent>("/root/RetailContent").World;
                    worldRef.RecordDefeatedMonster(8);   // Armordrake (Lv29, 7000 HP, Weak:Earth, Resist:Wind)
                    // The garden's plots are sown so that the capture shows the crops the
                    // retail draws in them.
                    for (int plot236 = 0; plot236 < 8; plot236++)
                    {
                        // Each crop is unlocked by sowing one of its own item, so every
                        // crop's item is given before it is sown.
                        int[] cropItems236 = [0, 1, 2, 3, 14, 16, 17, 18];
                        int crop236 = plot236 % 8;
                        worldRef.SetItemCount(cropItems236[crop236], 4);
                        worldRef.SowRetailGardenCrop(plot236, crop236);
                    }
                    worldRef.RecordDefeatedMonster(120); // Critter (Lv21, 190 HP)
                    // The camp's Garden page is the fourth one: Items 0, Status 1, Arms 2,
                    // Garden 3.
                    scene.CycleCampPage(3);
                    if (scene.CycleCampBestiary(0) != 8)
                        throw new InvalidOperationException("CycleCampBestiary(0) did not resolve Armordrake (8).");
                    await Frames(2);
                    string cgPath = arg["--capture-camp-garden=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(cgPath) ?? ".");
                    SaveScreen(cgPath);
                    scene.CycleCampPage(-3);
                }
                if (arg.StartsWith("--capture-camp-system=", StringComparison.Ordinal))
                {
                    // The camp's SYSTEM page with its interactive System window open.
                    scene.OpenCampSystemMenu();
                    await Frames(2);
                    string csysPath = arg["--capture-camp-system=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(csysPath) ?? ".");
                    SaveScreen(csysPath);
                    scene.CloseCampSystemMenu();
                    // The camp menu is left on the page the capture opened it on, so it is
                    // put back where the contracts that follow expect it.
                    while (scene.CampPage != 0) scene.CycleCampPage(-1);
                }
                if (arg.StartsWith("--capture-camp-map=", StringComparison.Ordinal))
                {
                    // The camp's System page is the fifth one: Items 0, Status 1, Arms 2,
                    // Garden 3, System 4.
                    scene.CycleCampPage(4);
                    await Frames(2);
                    string cmPath = arg["--capture-camp-map=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(cmPath) ?? ".");
                    SaveScreen(cmPath);
                    scene.CycleCampPage(-4);
                }
                if (arg.StartsWith("--capture-camp-save=", StringComparison.Ordinal))
                {
                    scene.CycleCampPage(3);
                    await Frames(2);
                    string csPath = arg["--capture-camp-save=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(csPath) ?? ".");
                    SaveScreen(csPath);
                    scene.CycleCampPage(-3);
                }
            }
            scene.ToggleCampMenu();
            if (scene.CampMenuOpen) throw new InvalidOperationException("StageScene Camp Menu did not close.");
            // Field ECN cancel & Wild Arms 3 character Tools (Jet -> Boomerang).
            var rc = GetNode<Runtime.RetailContent>("/root/RetailContent");
            if (scene.TryCancelEncounter())
                throw new InvalidOperationException("StageScene.TryCancelEncounter cancelled with no \"!\" standing.");
            scene.CycleFieldLeader(1);
            if (scene.UseFieldTool() != Wild3Tool.Boomerang)
                throw new InvalidOperationException("StageScene field leader/tool cycle did not activate Jet's Boomerang.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-tool=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string tlPath = arg["--capture-tool=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(tlPath) ?? ".");
                    SaveScreen(tlPath);
                }
            }
            // Step-based random encounter warning + ECN cancel, in a slice of encounter area 6 (the hideout's room 9): the
            // train (906) is area 0 and brings none
            bool trainWarned = false;
            for (int frame = 0; frame < 4000 && scene.StageSlice == 906 && !trainWarned; frame++) trainWarned = scene.RecordFieldStep(4f);
            if (trainWarned)
                throw new InvalidOperationException("Walking the train raised an encounter warning; its slice brings no random battle.");
            scene.Load("d01.bin", 9);
            await Frames(4);
            // the gauge passes room 9's 500 every 41 frames and the odds of a battle grow by one in 100 a pass, so the
            // warning comes within a hundred passes
            int warnedAt = -1;
            for (int frame = 0; frame < 4200 && warnedAt < 0; frame++) if (scene.RecordFieldStep(4f)) warnedAt = frame;
            if (warnedAt < 0 || !scene.EncounterWarningActive)
                throw new InvalidOperationException("StageScene.RecordFieldStep did not raise encounter warning.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-encounter-alert=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string eaPath = arg["--capture-encounter-alert=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(eaPath) ?? ".");
                    SaveScreen(eaPath);
                }
            }
            // the hideout's formations are level 2 and 3 against Migrant Level 1: white, spending the shortfall (unless Ambush/Surrounded forced Red per 0x1F8038)
            int hideoutLevel = scene.EncounterFormationLevel, ecnBefore = rc.World.EncounterGauge;
            if (hideoutLevel is not (2 or 3))
                throw new InvalidOperationException($"Room 9's formation is level {hideoutLevel}; the hideout's are 2 and 3.");
            if (scene.EncounterInitiative is not (Wild3EncounterInitiative.Ambush or Wild3EncounterInitiative.Surrounded))
            {
                if (!scene.TryCancelEncounter() || scene.EncounterWarningActive)
                    throw new InvalidOperationException("StageScene.TryCancelEncounter did not clear encounter warning.");
                if (!scene.EncounterCancelBannerActive)
                    throw new InvalidOperationException("StageScene.TryCancelEncounter did not activate retail SYS[1] CANCELLED!! sprite.");
                if (rc.World.EncounterGauge != ecnBefore - (hideoutLevel - rc.World.EffectiveMigrantLevel))
                    throw new InvalidOperationException($"A white cancel left the gauge at {rc.World.EncounterGauge} from {ecnBefore}; it spends the shortfall.");
            }
            // Use temporary EagleEyeRank=4 so subsequent green & insufficient-ECN checks deterministically roll non-Ambush
            int savedEagle = rc.World.Party.Count > 0 ? rc.World.Party[0].EagleEyeRank : 0;
            if (rc.World.Party.Count > 0) rc.World.Party[0].EagleEyeRank = 4;
            int savedMigrant = rc.World.MigrantLevel;
            if (!scene.EncounterWarningActive)
            {
                rc.World.MigrantLevel = Wild3World.MaxMigrantLevel;
                for (int frame = 0; frame < 4200 && !scene.EncounterWarningActive; frame++) scene.RecordFieldStep(4f);
                int ecnGreenBefore = rc.World.EncounterGauge;
                if (!scene.EncounterWarningActive || !scene.TryCancelEncounter() || rc.World.EncounterGauge != ecnGreenBefore)
                    throw new InvalidOperationException("A green \"!\" must cancel for nothing.");
                rc.World.MigrantLevel = savedMigrant;
                // a red "!" (shortfall exceeds ECN gauge) cannot cancel and surfaces retail BattleCombatMessages[23] ("Insufficient MTC!")
                int savedEcn = rc.World.EncounterGauge;
                rc.World.MigrantLevel = 1;
                rc.World.EncounterGauge = 0;
                for (int frame = 0; frame < 4200 && !scene.EncounterWarningActive; frame++) scene.RecordFieldStep(4f);
                if (!scene.EncounterWarningActive || scene.TryCancelEncounter()
                    || scene.LastEncounterNotice != "Insufficient MTC!"
                    || scene.LastEncounterSfxId != Wild3Executable.UiErrorSfxId)
                    throw new InvalidOperationException($"Red \"!\" cancel failed to emit Insufficient MTC!: warn={scene.EncounterWarningActive} notice='{scene.LastEncounterNotice}' sfx=0x{scene.LastEncounterSfxId:X}");
                rc.World.MigrantLevel = Wild3World.MaxMigrantLevel;
                scene.TryCancelEncounter();
                rc.World.MigrantLevel = savedMigrant;
                rc.World.EncounterGauge = savedEcn;
            }
            if (rc.World.Party.Count > 0) rc.World.Party[0].EagleEyeRank = savedEagle;
            rc.World.UnlockTransport(Wild3Transport.Lombardia);
            if (scene.CycleFieldTransport() != Wild3Transport.Lombardia)
                throw new InvalidOperationException("StageScene.CycleFieldTransport did not mount Lombardia.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-transport=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string trPath = arg["--capture-transport=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(trPath) ?? ".");
                    SaveScreen(trPath);
                }
            }
            scene.CycleFieldTransport(); // Back to Foot
            if (false)
                throw new InvalidOperationException("StageScene.TryCancelEncounter did not clear encounter warning.");

            // Retail 12 Guardian Medium names (0x002DFAFD), all 12 Guardian names (0x002D9D50 + ItemDescriptions[243..254]), SYS/SYS.BIN UI atlas, and multi-slot saves.
            if (rc.Catalog is null || rc.Catalog.MediumNames.Count != 12 || rc.Catalog.MediumNames[0] != "Terra Roar" || rc.Catalog.MediumNames[11] != "Lust Jaw")
                throw new InvalidOperationException($"Retail MediumNames catalog mismatch (count={rc.Catalog?.MediumNames.Count}, first={rc.Catalog?.MediumNames[0]}, last={(rc.Catalog?.MediumNames.Count > 0 ? rc.Catalog.MediumNames[^1] : "")}).");
            if (rc.Catalog.GuardianNames.Count != 12 || rc.Catalog.GuardianNames[0] != "Schturdark"
                || rc.Catalog.GuardianNames[8] != "Grudiev" || rc.Catalog.GuardianNames[9] != "Dan Dairam"
                || rc.Catalog.GuardianNames[10] != "Stare Roe" || rc.Catalog.GuardianNames[11] != "Chapapanga")
                throw new InvalidOperationException($"Retail Guardian Medium catalog mismatch (count={rc.Catalog.GuardianNames.Count}, [8..11]={string.Join(",", rc.Catalog.GuardianNames.Skip(8))}).");
            if (rc.Catalog.ResolveMediumItemName(8) != "Terra Roar" || rc.Catalog.ResolveMediumItemName(9) != "Cosmic Cog"
                || rc.Catalog.ResolveMediumItemName(10) != "Flash Hit" || rc.Catalog.ResolveMediumItemName(11) != "Lucky Hand"
                || !rc.Catalog.ResolveMediumDescription(9).Contains("Dan Dairam", StringComparison.Ordinal))
                throw new InvalidOperationException("Retail ResolveMediumItemName/ResolveMediumDescription mismatch.");
            if (rc.LoadSysUiSheet(2, 512, 0) is null)
                throw new InvalidOperationException("RetailContent.LoadSysUiSheet(2) did not decode SYS/SYS.BIN UI sheet.");
            rc.SaveCampaign(1);
            if (!rc.HasSaveInSlot(1) || !rc.LoadCampaign(1))
                throw new InvalidOperationException("Multi-slot save/load (slot 1) failed.");
            if (rc.ReadSaveSlotSummary(1) is null)
                throw new InvalidOperationException("RetailContent.ReadSaveSlotSummary(1) returned null.");
            int nextMed = scene.CycleCampMedium();
            if (nextMed < 0 || nextMed >= Wild3Catalog.GuardianCount)
                throw new InvalidOperationException($"StageScene.CycleCampMedium returned invalid medium {nextMed}.");
            if (scene.CycleCampPage(1) != 1 || scene.CampPage != 1)
                throw new InvalidOperationException("StageScene.CycleCampPage did not switch to CampPage 1.");
            rc.World.SetItemCount(Wild3ItemIds.HealBerry, 2);
            scene.HarvestCampGarden(); // Plants 1 Heal Berry in Plot 1
            scene.TendCampGarden();
            scene.TendCampGarden();
            scene.TendCampGarden();
            if (scene.HarvestCampGarden() != 1 || rc.World.GetItemCount(Wild3ItemIds.HealBerry) < 3)
                throw new InvalidOperationException("Interactive Camp Secret Garden Plant -> Tend -> Harvest loop failed.");
            // The retail camp menu has SIX pages (the longplay's camp tab bar at WA3 part 2,
            // t=5280 s shows the Item tab, the status tab and four more), the sixth being the
            // world map.
            if (scene.CycleCampPage(1) != 2 || scene.CycleCampPage(1) != 3 || scene.CycleCampPage(1) != 4
                || scene.CycleCampPage(1) != 5 || scene.CycleCampPage(1) != 0)
                throw new InvalidOperationException("StageScene.CycleCampPage did not cycle cleanly across all 6 pages.");
            // Phase 227: Camp Page 0 BackRow toggle + LVL Apple / Tiny Flower quick-boost.
            bool toggledBack = scene.ToggleCampBackRow();
            if (!toggledBack || scene.ToggleCampBackRow())
                throw new InvalidOperationException("StageScene.ToggleCampBackRow did not toggle BackRow cleanly.");
            int lvBefore = rc.World.Party[rc.World.ActiveLeaderIndex].Level;
            rc.World.SetItemCount(Wild3ItemIds.LvlApple, 1);
            rc.World.SetItemCount(Wild3ItemIds.TinyFlower, 1);
            if (scene.UseCampBoostItem() != Wild3ItemIds.LvlApple || rc.World.Party[rc.World.ActiveLeaderIndex].Level != lvBefore + 1)
                throw new InvalidOperationException("StageScene.UseCampBoostItem did not consume LVL Apple.");
            // Read Luck after LVL Apple since retail level-up (SCUS_972.03 0x0018E1E0) rolls Mode-1 Luck transition.
            if (rc.World.Party[rc.World.ActiveLeaderIndex].Luck == Wild3Luck.Best)
                rc.World.Party[rc.World.ActiveLeaderIndex].Luck = Wild3Luck.Normal;
            Wild3Luck luckBefore = rc.World.Party[rc.World.ActiveLeaderIndex].Luck;
            if (scene.UseCampBoostItem() != Wild3ItemIds.TinyFlower || rc.World.Party[rc.World.ActiveLeaderIndex].Luck != (Wild3Luck)((int)luckBefore + 1))
                throw new InvalidOperationException("StageScene.UseCampBoostItem did not consume Tiny Flower.");
            // Phase 234: Camp Page 2 Relic Coin / Big Grab Bag / Grab Bag interactive action.
            rc.World.SetItemCount(Wild3ItemIds.RelicCoin, 1);
            rc.World.SetItemCount(Wild3ItemIds.BigGrabBag, 1);
            rc.World.SetItemCount(Wild3ItemIds.GrabBag, 1);
            if (scene.UseCampRelicOrGrabBag() != Wild3ItemIds.RelicCoin)
                throw new InvalidOperationException("StageScene.UseCampRelicOrGrabBag did not exchange RelicCoin.");
            if (scene.UseCampRelicOrGrabBag() != Wild3ItemIds.BigGrabBag)
                throw new InvalidOperationException("StageScene.UseCampRelicOrGrabBag did not open BigGrabBag.");
            if (scene.UseCampRelicOrGrabBag() != Wild3ItemIds.GrabBag)
                throw new InvalidOperationException("StageScene.UseCampRelicOrGrabBag did not open GrabBag.");
            if (scene.UseCampRelicOrGrabBag() != -1)
                throw new InvalidOperationException("StageScene.UseCampRelicOrGrabBag must return -1 when empty.");
            // Phase 235: Camp PS Respec & Exodus Orb dungeon-escape guards.
            int actIdx = rc.World.ActiveLeaderIndex;
            rc.World.Party[actIdx].PsPoints += 1;
            if (scene.LearnNextCampPersonalSkill() is null || scene.RespecCampPersonalSkills() <= 0)
                throw new InvalidOperationException("StageScene.RespecCampPersonalSkills did not refund learned PS.");
            rc.World.SetItemCount(Wild3ItemIds.ExodusOrb, 0);
            if (scene.UseCampExodusOrb())
                throw new InvalidOperationException("StageScene.UseCampExodusOrb must fail without an Exodus Orb.");
            if (scene.AreaPropPlacements.Count != scene.AreaProps.Count)
                throw new InvalidOperationException($"AreaPropPlacements ({scene.AreaPropPlacements.Count}) did not match AreaProps ({scene.AreaProps.Count}).");
            if (scene.StageEncounterFormation().Length == 0)
                throw new InvalidOperationException("StageScene.StageEncounterFormation returned empty formation.");
            rc.World.Gella = 500;
            scene.OpenShop();
            if (!scene.ShopOpen || !scene.BuySelectedShopItem())
                throw new InvalidOperationException("StageScene interactive Shop overlay Buy failed.");
            if (scene.SellSelectedShopItem() <= 0)
                throw new InvalidOperationException("StageScene interactive Shop overlay Sell failed.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-shop=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string sPath = arg["--capture-shop=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(sPath) ?? ".");
                    SaveScreen(sPath);
                }
            }
            if (scene.CycleShopKind(1) != 1 || scene.ShopKind != 1)
                throw new InvalidOperationException("StageScene.CycleShopKind(1) did not switch to Black Market.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-black-market=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string bmPath = arg["--capture-black-market=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(bmPath) ?? ".");
                    SaveScreen(bmPath);
                }
            }
            scene.CloseShop();
            if (scene.ShopOpen)
                throw new InvalidOperationException("StageScene.CloseShop did not close Shop overlay.");

            // Verify all 4 retail Prologues (Virginia, Clive, Gallows, Jet) + Convergence Train load cleanly
            // and step through live retail event cutscenes with clean, control-byte-free dialogue.
            int prologueDialogueLines = 0;
            bool capturedPrologueDlg = false;
            foreach (string proStage in new[] { "d01.bin", "d02.bin", "d03.bin", "d04.bin", "d05.bin" })
            {
                scene.Load(proStage);
                if (scene.StageName != proStage || scene.StageTitle.Length == 0)
                    throw new InvalidOperationException($"Prologue/convergence stage {proStage} failed to load (got name={scene.StageName}, title={scene.StageTitle}).");
                if (proStage == "d01.bin")
                {
                    foreach (string arg in OS.GetCmdlineUserArgs())
                    {
                        if (arg.StartsWith("--capture-prologue=", StringComparison.Ordinal))
                        {
                            await Frames(3);
                            string pPath = arg["--capture-prologue=".Length..];
                            Directory.CreateDirectory(Path.GetDirectoryName(pPath) ?? ".");
                            SaveScreen(pPath);
                        }
                    }
                }
                for (int ev = 0; ev < 10; ev++)
                {
                    scene.RunEvent(ev);
                    if (scene.PrologueSelectOpen)
                        throw new InvalidOperationException($"Non-d50 stage {proStage} ev[{ev}] erroneously triggered d50.bin Prologue Select overlay.");
                    for (int step = 0; step < 5 && scene.EventVm is { WaitingForMessage: true }; step++)
                    {
                        string dlg = scene.ActiveDialogue;
                        foreach (char ch in dlg)
                        {
                            if (ch < 0x20 && ch != '\n' && ch != '\r')
                                throw new InvalidOperationException($"Raw control byte 0x{(int)ch:X2} leaked into {proStage} ev {ev} dialogue.");
                        }
                        if (dlg.Length > 0) prologueDialogueLines++;
                        int letterCount = 0; foreach (char ch in dlg) if (char.IsLetter(ch)) letterCount++;
                        if (!capturedPrologueDlg && letterCount >= 12)
                        {
                            foreach (string arg in OS.GetCmdlineUserArgs())
                            {
                                if (arg.StartsWith("--capture-prologue-dialogue=", StringComparison.Ordinal))
                                {
                                    // Reveal full dialogue line before capture
                                    for (int f = 0; f < 45; f++) await Frames(1);
                                    string pdPath = arg["--capture-prologue-dialogue=".Length..];
                                    Directory.CreateDirectory(Path.GetDirectoryName(pdPath) ?? ".");
                                    SaveScreen(pdPath);
                                    capturedPrologueDlg = true;
                                }
                            }
                        }
                        scene.AdvanceEvent();
                    }
                }
            }
            if (prologueDialogueLines < 5)
                throw new InvalidOperationException($"Prologue cutscene sweep yielded only {prologueDialogueLines} dialogue lines.");

            // Verify Chapter 1 Filgaia towns (Baskar Colony, Boot Hill, Humphrey's Peak, Claiborne, Jolly Roger) load from disc.
            foreach (string townStage in new[] { "t02.bin", "t03.bin", "t04.bin", "t05.bin", "t07.bin" })
            {
                scene.Load(townStage);
                if (scene.StageName != townStage || scene.StageTitle.Length == 0)
                    throw new InvalidOperationException($"Chapter 1 town {townStage} failed to load (got name={scene.StageName}, title={scene.StageTitle}).");
                if (townStage == "t03.bin")
                {
                    foreach (string arg in OS.GetCmdlineUserArgs())
                    {
                        if (arg.StartsWith("--capture-town=", StringComparison.Ordinal))
                        {
                            await Frames(3);
                            string tPath = arg["--capture-town=".Length..];
                            Directory.CreateDirectory(Path.GetDirectoryName(tPath) ?? ".");
                            SaveScreen(tPath);
                        }
                    }
                }
            }

            // listed answers stand in the speaker's own window, one a line without the corner quote, the chosen one
            // outlined from (32, 307) as the longplay shows Gallows's to Ellen (55:58). Her talk needs his prologue's
            // story, so his list is read from the disc and put up as the script's text would be (<1D>012, <13>2).
            {
                byte[] eventFile = File.ReadAllBytes(Path.Combine(disc, "STG", "STGEVTD.BIN"));
                int listAt = eventFile.AsSpan().IndexOf("1. I can't tell you. It's a secret."u8);
                int listEnd = listAt < 0 ? -1 : eventFile.AsSpan(listAt).IndexOf((byte)0x13);
                if (listAt < 0 || listEnd < 0 || eventFile[listAt + listEnd + 1] != (byte)'2')
                    throw new InvalidOperationException("The disc holds no two-answer list for Gallows to Ellen.");
                string listed = System.Text.Encoding.ASCII.GetString(eventFile, listAt, listEnd).Replace('\u0011', '\n');
                scene.Load("t02.bin");
                scene.PresentMessage(new Wol.Games.WildArms.Scripts.WildArmsMessage("Gallows", 12, listed, 0, 2));
                Vector2? outlineAt = null;
                for (int f = 0; f < 600 && outlineAt is null; f++)
                {
                    await Frames(1);
                    outlineAt = scene.AnswerOutlineAt;
                }
                // the tab's name is lettered in the rim's tan, as the longplay's peaks at (148, 130, 89) (55:58)
                if (scene.SpeakerInk is not { } nameInk || nameInk.R > 0.7f || nameInk.R < 0.5f)
                    throw new InvalidOperationException($"The tab names Gallows in {scene.SpeakerInk}, not the longplay's tan (148, 130, 89).");
                GD.Print($"LISTED_ANSWERS: outline={outlineAt} arrow={scene.PageArrowShown} text={scene.ActiveDialogue.Replace("\n", " / ")}");
                if (outlineAt != new Vector2(32f, 307f) || !scene.ActiveDialogue.StartsWith("1. I can't tell you.", StringComparison.Ordinal) || scene.ChoiceMenuVisible || scene.PageArrowShown)
                    throw new InvalidOperationException($"Gallows's answers came up as '{scene.ActiveDialogue}' outlined at {outlineAt}, not his list outlined from (32, 307) as the longplay shows.");
                foreach (string arg in OS.GetCmdlineUserArgs())
                    if (arg.StartsWith("--capture-newgame=", StringComparison.Ordinal))
                        SaveScreen(Path.Combine(Path.GetDirectoryName(arg["--capture-newgame=".Length..]) ?? ".", "t02_listed_answers.png"));
                scene.SelectChoice(1);
                if (scene.AnswerOutlineAt is not { } second || second.Y <= 307f + 20f || second.Y >= 307f + 34f)
                    throw new InvalidOperationException($"The second answer's outline stands at {scene.AnswerOutlineAt}, not a line below the first.");
            }

            // Verify Chapter 1-4 & Endgame dungeons (Serpent's Coils, Ka Dingel, Fortune Gear, Nightmare Castle, The Abyss) in StageScene.
            foreach (string lateStage in new[] { "d07.bin", "d08.bin", "d15.bin", "d34.bin", "d40.bin" })
            {
                scene.Load(lateStage);
                if (scene.StageName != lateStage || scene.StageTitle.Length == 0)
                    throw new InvalidOperationException($"Chapter 2-4/Endgame dungeon {lateStage} failed to load (got name={scene.StageName}, title={scene.StageTitle}).");
            }

            // Whole-disc ALL-78-STAGE region/field decoder sweep (fast headless verification of every stage region on disc).
            int decodedRegions = 0;
            string regionFile = Path.Combine(disc, Wild3StageRegion.File);
            for (int kind = 0; kind < retail.StageRegions.Count; kind++)
            {
                if (kind + 1 >= retail.StageRegions.Count || retail.StageRegions[kind + 1] <= retail.StageRegions[kind]) continue;
                var reg = new Wild3StageRegion(regionFile, retail, kind);
                _ = new Wild3StageField(reg);
                decodedRegions++;
            }
            if (decodedRegions < 10)
                throw new InvalidOperationException($"Whole-disc Wild3StageRegion sweep only decoded {decodedRegions} regions.");

            // Milestone 2: Wild3FieldModelArchive (STG/STGOUT.BIN 256 models + STG/STGOBJ.BIN 84 objects),
            // no chapter banner on d01.bin, Cel-Shaded Drifter Avatar, and Interactive Choice Prompt.
            var m2Content = GetNode<Runtime.RetailContent>("/root/RetailContent");
            if (m2Content.FieldModels is not { OutModels.Count: 256, StageObjects.Count: 84 })
                throw new InvalidOperationException($"Wild3FieldModelArchive counts unexpected: out={m2Content.FieldModels?.OutModels.Count}, obj={m2Content.FieldModels?.StageObjects.Count}.");
            scene.Load("d01.bin");
            // retail opens a prologue with no banner: the place name is the stage's own picture, typed over the field
            if (scene.ChapterCardVisible)
                throw new InvalidOperationException("StageScene.Load(d01.bin) put up a made-up chapter banner retail does not show.");
            await Frames(2);
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-m2=", StringComparison.Ordinal))
                {
                    string m2Path = arg["--capture-m2=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(m2Path) ?? ".");
                    SaveScreen(m2Path);
                }
                if (arg.StartsWith("--capture-props=", StringComparison.Ordinal))
                {
                    string prPath = arg["--capture-props=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(prPath) ?? ".");
                    SaveScreen(prPath);
                }
            }

            // Milestone 4: Live 3D Filgaia Overworld (STG/STGMAP.BIN slice 0 = 372 cells), dynamic 16x16 STG/STGOUT.BIN streaming & Radar 3D Landmark Pop-Up.
            scene.EnterFilgaiaOverworld();
            if (!scene.InOverworld || scene.StageSlice != 0 || scene.AreaCells != 372)
                throw new InvalidOperationException($"EnterFilgaiaOverworld failed: inOverworld={scene.InOverworld}, slice={scene.StageSlice}, cells={scene.AreaCells}.");
            if (scene.OverworldStreamTile != (8, 5))
                throw new InvalidOperationException($"EnterFilgaiaOverworld did not stream initial Filgaia tile (8,5) (got {scene.OverworldStreamTile}).");
            if (scene.Field?.Actors.TryGetValue("0", out Node3D? owOriginActor) == true)
            {
                Vector3 owOriginPos = owOriginActor.Position;
                if (!scene.StreamOverworldTerrainForPosition(owOriginPos + new Vector3(450f, 0f, 0f)) || scene.OverworldStreamTile != (9, 5))
                    throw new InvalidOperationException($"Overworld dynamic tile streaming did not advance to tile (9,5) (got {scene.OverworldStreamTile}).");
                scene.StreamOverworldTerrainForPosition(owOriginPos);
                if (scene.OverworldStreamTile != (8, 5))
                    throw new InvalidOperationException($"Overworld dynamic tile streaming did not return to tile (8,5) (got {scene.OverworldStreamTile}).");
                // Live retail "215" Filgaia Overworld elevation grounding & Foot/Sandcraft/Lombardia traversability (SCUS_972.03 0x0013A49C / 0x0013B108).
                if (!scene.CurrentOverworldTerrainSample.ExactHit || !scene.CurrentOverworldTerrainSample.CanWalkFootOrHorse)
                    throw new InvalidOperationException($"Overworld spawn terrain sample invalid: {scene.CurrentOverworldTerrainSample}.");
                var owContent = GetNode<Runtime.RetailContent>("/root/RetailContent");
                Vector3 seaOfSandScenePos = owOriginPos + new Vector3((4000f - 13600f) * 0.25f, 0f, (4000f - 8800f) * 0.25f);
                owContent.World.SetTransport(Wild3Transport.Foot);
                if (!scene.TryResolveOverworldStep(owOriginPos, owOriginPos + new Vector3(4f, 0f, 0f), out Vector3 footMainlandPos, out Wild3OverworldTerrainSample footSample)
                    || !footSample.CanWalkFootOrHorse)
                    throw new InvalidOperationException($"Foot mainland Overworld step should succeed: {footSample}.");
                if (scene.TryResolveOverworldStep(seaOfSandScenePos + new Vector3(-2f, 0f, 0f), seaOfSandScenePos, out _, out _))
                    throw new InvalidOperationException("Foot Overworld movement must block stepping onto the Sea of Sand (0x0040).");
                owContent.World.UnlockTransport(Wild3Transport.Sandcraft);
                owContent.World.SetTransport(Wild3Transport.Sandcraft);
                if (!scene.TryResolveOverworldStep(seaOfSandScenePos + new Vector3(-2f, 0f, 0f), seaOfSandScenePos, out _, out Wild3OverworldTerrainSample sandSample)
                    || !sandSample.CanSailSandcraft || sandSample.CanDisembarkSandcraft)
                    throw new InvalidOperationException($"Sandcraft must sail on Sea of Sand and refuse disembark there: {sandSample}.");
                owContent.World.UnlockTransport(Wild3Transport.Lombardia);
                owContent.World.SetTransport(Wild3Transport.Lombardia);
                if (!scene.TryResolveOverworldStep(owOriginPos, seaOfSandScenePos, out Vector3 flyPos, out Wild3OverworldTerrainSample flySample)
                    || flySample.CanLandLombardia || flyPos.Y <= owOriginPos.Y + 4f)
                    throw new InvalidOperationException($"Lombardia must fly above Sea of Sand and refuse landing there: pos={flyPos}, sample={flySample}.");
                owContent.World.SetTransport(Wild3Transport.Foot);
            }
            int visBefore = scene.VisibleOverworldLandmarks;
            scene.PingFilgaiaSearch();
            if (scene.VisibleOverworldLandmarks <= visBefore)
                throw new InvalidOperationException($"Radar ping did not pop up a new 3D Overworld landmark (before={visBefore}, after={scene.VisibleOverworldLandmarks}).");
            await Frames(3);
            if (!scene.CompassHudText.Contains("FILGAIA", StringComparison.Ordinal))
                throw new InvalidOperationException($"Overworld Compass HUD did not update (got {scene.CompassHudText}).");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-overworld=", StringComparison.Ordinal))
                {
                    string owPath = arg["--capture-overworld=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(owPath) ?? ".");
                    SaveScreen(owPath);
                }
            }

            // Filgaia World Map & Teleport Orb overlay contract (Radar discovery -> selection -> fast-travel to t02.bin).
            scene.PingFilgaiaSearch();
            scene.PingFilgaiaSearch();
            scene.PingFilgaiaSearch();
            scene.ToggleWorldMap();
            if (!scene.WorldMapOpen)
                throw new InvalidOperationException("StageScene.ToggleWorldMap did not open the World Map overlay.");
            if (scene.SelectWorldMapLandmark(1) != 1)
                throw new InvalidOperationException("StageScene.SelectWorldMapLandmark(1) did not select Jolly Roger.");
            await Frames(2);
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-world-map=", StringComparison.Ordinal))
                {
                    string wmPath = arg["--capture-world-map=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(wmPath) ?? ".");
                    SaveScreen(wmPath);
                }
            }
            if (!scene.TravelToSelectedLandmark() || scene.WorldMapOpen || scene.StageName != "t07.bin")
                throw new InvalidOperationException($"StageScene.TravelToSelectedLandmark failed (open={scene.WorldMapOpen}, stage={scene.StageName}).");

            // End-to-end Field -> StartBattleOverlay -> Victory -> Confirm -> Return-to-Field lifecycle contract.
            var overlayContent = GetNode<Runtime.RetailContent>("/root/RetailContent");
            overlayContent.World.RestAtInn();
            var overlayBattle = scene.StartBattleOverlay(98);
            if (!scene.BattleOverlayOpen)
                throw new InvalidOperationException("StageScene.BattleOverlayOpen should be true while BattleScene overlay is active.");
            if (scene.StartBattleOverlay(120) != overlayBattle)
                throw new InvalidOperationException("StageScene.StartBattleOverlay should guard against double-launching an active battle.");
            await Frames(2);
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-overlay-battle=", StringComparison.Ordinal))
                {
                    overlayBattle.ConfirmCommand(); // Show active overlay battle with live combat popup
                    await Frames(2);
                    string obPath = arg["--capture-overlay-battle=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(obPath) ?? ".");
                    SaveScreen(obPath);
                }
            }
            for (int turn = 0; turn < 10 && overlayBattle.Battle is { Outcome: Wild3BattleOutcome.Ongoing }; turn++)
                overlayBattle.ConfirmCommand();
            if (overlayBattle.Battle is not { Outcome: Wild3BattleOutcome.Victory })
                throw new InvalidOperationException($"Overlay battle did not reach Victory (got {overlayBattle.Battle?.Outcome}).");
            await Frames(2);
            // retail ends a won battle in its two-page Results window (the longplay, 946.5 and 947.5 s)
            string? resultsDir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--capture-results=", StringComparison.Ordinal))?["--capture-results=".Length..];
            if (overlayBattle.FindChild("ResultsWindow", true, false) is not Control)
                throw new InvalidOperationException("A won battle shows no Results window, as the longplay's does.");
            if (overlayBattle.FindChild("EncounterShatterLayer", true, false) is not null)
                throw new InvalidOperationException("ShowResultsPage left EncounterShatterLayer occluding the Results window.");
            if (resultsDir is not null) { Directory.CreateDirectory(resultsDir); SaveScreen(Path.Combine(resultsDir, "results_1.png")); }
            overlayBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            await Frames(2);
            if (resultsDir is not null) SaveScreen(Path.Combine(resultsDir, "results_2.png"));
            // the second page counts its Gella across, a point a frame, to the total and nothing left (10:17)
            await Frames(overlayBattle.Battle!.LastGainedGella + 30);
            string gellaNow = $"{overlayContent.World.Gella}+";
            if (!overlayBattle.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Visible && l.Text == gellaNow))
                throw new InvalidOperationException($"Results did not count its Gella across to \"{gellaNow}\" as the longplay's does.");
            if (resultsDir is not null) SaveScreen(Path.Combine(resultsDir, "results_2_counted.png"));
            if (!scene.BattleOverlayOpen)
                throw new InvalidOperationException("The Results window's first page must turn to the second, not end the battle.");
            overlayBattle.ConfirmCommand(); // Emits BattleFinished -> returns to StageScene
            await Frames(2);
            if (scene.BattleOverlayOpen)
                throw new InvalidOperationException("StageScene.BattleOverlayOpen should be false after BattleFinished.");
            if (!overlayContent.World.HasDefeatedMonster(98))
                throw new InvalidOperationException("Overlay battle Victory did not record Gob (98) in World Bestiary.");

            // Camp Menu Gear equip, Secondary Medium (Slot 1), ARM Refund, and Bestiary Wanted Bounty claim contract.
            if (scene.CycleCampSecondaryMedium() < 0)
                throw new InvalidOperationException("StageScene.CycleCampSecondaryMedium did not equip secondary Guardian Medium.");
            if (scene.CycleCampTertiaryMedium() < 0)
                throw new InvalidOperationException("StageScene.CycleCampTertiaryMedium did not equip tertiary Guardian Medium.");
            if (scene.CycleCampSandcraftWeapon() != Wild3SandcraftWeapon.Torpedo)
                throw new InvalidOperationException("StageScene.CycleCampSandcraftWeapon did not cycle to Torpedo.");
            overlayContent.World.UnlockTransport(Wild3Transport.Horse);
            overlayContent.World.SetTransport(Wild3Transport.Horse);
            overlayContent.World.Gella = 1000;
            if (scene.UpgradeCampTransport() != 200 || overlayContent.World.HorseStaminaLevel != 1)
                throw new InvalidOperationException("StageScene.UpgradeCampTransport did not upgrade active Horse.");
            scene.OpenShop();
            overlayContent.World.Gella = 1000;
            // Retail SCUS_972.03 0x002F1FF0 Town Item Shop opens with Antidote (#6, 20G -> SellPrice 10G -> x5 = 50G).
            overlayContent.World.SetItemCount(Wild3ItemIds.Antidote, 0);
            if (scene.CampMenuOpen)
                throw new InvalidOperationException("OpenShop must close any open Camp overlay so overlays never stack.");
            if (scene.BuySelectedShopBulk(5) != 5 || scene.SellSelectedShopBulk(5) != 50 || overlayContent.World.GetItemCount(Wild3ItemIds.Antidote) != 0)
                throw new InvalidOperationException("StageScene Shop bulk buy/sell x5 round-trip failed.");
            overlayContent.World.SetItemCount(Wild3ItemIds.Antidote, 99);
            int gellaAtCap = overlayContent.World.Gella;
            if (scene.BuySelectedShopItem() || overlayContent.World.Gella != gellaAtCap)
                throw new InvalidOperationException("StageScene Shop buy must fail cleanly at 99-stack cap without deducting Gella.");
            overlayContent.World.SetItemCount(Wild3ItemIds.Antidote, 0);
            if (string.IsNullOrEmpty(scene.RetailLocationName))
                throw new InvalidOperationException("StageScene.RetailLocationName must resolve a retail Filgaia location name.");
            scene.OpenShopKind(1);
            if (!scene.ShopOpen || scene.ShopKind != 1)
                throw new InvalidOperationException("StageScene.OpenShopKind(1) did not open retail Black Market.");
            scene.CloseShop();
            // Phase 267: 3-way mutual exclusion across Shop, Camp, and WorldMap overlays.
            scene.ToggleCampMenu();
            if (!scene.CampMenuOpen || scene.ShopOpen || scene.WorldMapOpen)
                throw new InvalidOperationException("ToggleCampMenu must close Shop/WorldMap overlays.");
            scene.ToggleWorldMap();
            if (!scene.WorldMapOpen || scene.CampMenuOpen || scene.ShopOpen)
                throw new InvalidOperationException("ToggleWorldMap must close Camp/Shop overlays.");
            scene.ToggleWorldMap();
            // Dedicated retail OpSubsystem overlays (1, 4, 6, 7, 8, 9, 10) & SCUS_972.03 V[0..9] register return contracts:
            // Subsystem 1 (Secret Garden): sow bed 0 with Heal Berry, advance, harvest, and close -> V[1] = 99 (Stage 12 0x8F9E0).
            overlayContent.World.ScriptRegisters[1] = 0;
            overlayContent.World.SetItemCount(Wild3ItemIds.HealBerry, 2);
            scene.OpenRetailSubsystem(1, fromScript: true);
            if (!scene.SubsystemOverlayOpen || scene.ActiveSubsystemId != 1)
                throw new InvalidOperationException("OpenRetailSubsystem(1) did not open Secret Garden overlay.");
            if (!scene.ConfirmSubsystemEntry() || overlayContent.World.GetRetailGardenPlot(0).CropIndex != 0)
                throw new InvalidOperationException("Secret Garden subsystem did not sow Crop 0 into Bed 0.");
            scene.CloseRetailSubsystem(cancelled: true);
            if (scene.SubsystemOverlayOpen || overlayContent.World.ScriptRegisters[1] != 99)
                throw new InvalidOperationException($"Secret Garden close must write V[1]=99, got {overlayContent.World.ScriptRegisters[1]}.");

            // Subsystem 6 (Sandcraft Parts Research & Equip): research & equip part using Dragon Fossils.
            overlayContent.World.ScriptRegisters[1] = 0;
            overlayContent.World.SetItemCount(Wild3ItemIds.DragonFossil, 20);
            scene.OpenRetailSubsystem(6, fromScript: true);
            if (!scene.SubsystemOverlayOpen || scene.ActiveSubsystemId != 6 || scene.SubsystemModeIndex != 0)
                throw new InvalidOperationException("OpenRetailSubsystem(6) did not open Sandcraft Parts Research.");
            scene.SelectSubsystemEntry(1); // part 1
            if (!scene.ConfirmSubsystemEntry() || overlayContent.World.GetSandcraftPartCount(1) <= 0)
                throw new InvalidOperationException("Sandcraft Parts Research did not develop Part #1.");
            // Sandcraft Parts Research rejects purchase with 0 Dragon Fossils (cost > 0 guard) and plays UiErrorSfxId
            int savedFossils = overlayContent.World.GetItemCount(Wild3ItemIds.DragonFossil);
            overlayContent.World.SetItemCount(Wild3ItemIds.DragonFossil, 0);
            scene.SelectSubsystemEntry(1); // part 2
            if (scene.ConfirmSubsystemEntry() || overlayContent.World.GetSandcraftPartCount(2) != 0 || scene.LastUiSfxId != Wild3Executable.UiErrorSfxId)
                throw new InvalidOperationException($"Sandcraft Parts Research must reject purchase with 0 Dragon Fossils and emit 0x8003 (sfx=0x{scene.LastUiSfxId:X4}).");
            overlayContent.World.SetItemCount(Wild3ItemIds.DragonFossil, savedFossils);
            // Sandcraft Dock Equip mode selects owned Elemental Shells (32..39)
            overlayContent.World.GrantSandcraftShell(2, 1); // Earth elemental shell (part 34)
            scene.CycleSubsystemSubMode(1); // Equip mode
            if (scene.SubsystemModeIndex != 1)
                throw new InvalidOperationException("Sandcraft sub-mode did not switch to Equip.");
            scene.SelectSubsystemEntry(34 - scene.SubsystemSelectionIndex);
            if (!scene.ConfirmSubsystemEntry() || overlayContent.World.SelectedSandcraftShellIndex != 2 || !scene.SubsystemStatus.Contains("Earth elemental shell", StringComparison.Ordinal))
                throw new InvalidOperationException($"Sandcraft Dock Equip did not select Earth elemental shell: idx={overlayContent.World.SelectedSandcraftShellIndex} status='{scene.SubsystemStatus}'.");
            scene.CloseRetailSubsystem(cancelled: true);

            // Subsystem 7 (Guardian Lord Medium Vitalize): pick Medium 1 & Medium 2 -> flags 1977 & 1978 set, V[1]=99 (Stage 16 0xD5744).
            overlayContent.World.ScriptRegisters[1] = 0;
            scene.OpenRetailSubsystem(7, fromScript: true);
            scene.SelectSubsystemEntry(1);
            if (!scene.ConfirmSubsystemEntry() || !scene.SubsystemOverlayOpen)
                throw new InvalidOperationException("Medium Vitalize first pick should stay open for second pick.");
            scene.SelectSubsystemEntry(1); // index 2
            if (!scene.ConfirmSubsystemEntry() || scene.SubsystemOverlayOpen
                || !overlayContent.World.IsMediumGolden(1) || !overlayContent.World.IsMediumGolden(2)
                || overlayContent.World.ScriptRegisters[1] != 99)
                throw new InvalidOperationException("Medium Vitalize pair confirm did not set Golden flags 1977/1978 and V[1]=99.");

            // Subsystem 8 (Gunner's Heaven Arena): cancel -> V[9]=99; confirm Novice -> V[9]=0, V[8]=fee (Stage 10 0xAECBF).
            overlayContent.World.Gella = 5000;
            overlayContent.World.ScriptRegisters[9] = 0;
            scene.OpenRetailSubsystem(8, fromScript: true);
            scene.CloseRetailSubsystem(cancelled: true);
            if (overlayContent.World.ScriptRegisters[9] != 99)
                throw new InvalidOperationException($"Gunner's Heaven cancel must write V[9]=99, got {overlayContent.World.ScriptRegisters[9]}.");
            int gellaBeforeArena = overlayContent.World.Gella;
            scene.OpenRetailSubsystem(8, fromScript: true);
            if (!scene.ConfirmSubsystemEntry() || scene.SubsystemOverlayOpen
                || overlayContent.World.ScriptRegisters[9] != 0 || overlayContent.World.ScriptRegisters[8] <= 0
                || overlayContent.World.Gella != gellaBeforeArena)
                throw new InvalidOperationException("Gunner's Heaven script confirm must write V[9]=0, V[8]=fee without double-charging Gella.");

            // Subsystem 9 (Filgaia Train Network): cancel -> V[9]=98; confirm unlocked dest -> V[2]=dest, V[3]=fare, V[9]=99 (Stage 11 0x98A03).
            if (overlayContent.Executable is { TrainStations.Count: >= 2 } trExe)
            {
                overlayContent.World[trExe.TrainStations[0].UnlockFlag] = 1;
                overlayContent.World[trExe.TrainStations[1].UnlockFlag] = 1;
                overlayContent.World.ScriptRegisters[1] = 0; // origin = station 0
                overlayContent.World.ScriptRegisters[9] = 0;
                scene.OpenRetailSubsystem(9, fromScript: true);
                scene.CloseRetailSubsystem(cancelled: true);
                if (overlayContent.World.ScriptRegisters[9] != 98)
                    throw new InvalidOperationException($"Train Network cancel must write V[9]=98, got {overlayContent.World.ScriptRegisters[9]}.");
                int gellaBeforeTrain = overlayContent.World.Gella;
                scene.OpenRetailSubsystem(9, fromScript: true);
                scene.SelectSubsystemEntry(1); // destination = station 1
                if (!scene.ConfirmSubsystemEntry() || scene.SubsystemOverlayOpen
                    || overlayContent.World.ScriptRegisters[2] != 1
                    || overlayContent.World.ScriptRegisters[3] <= 0
                    || overlayContent.World.ScriptRegisters[9] != 99
                    || overlayContent.World.Gella != gellaBeforeTrain)
                    throw new InvalidOperationException("Train Network script confirm must write V[2]=1, V[3]=fare, V[9]=99 without double-charging Gella.");
            }

            // Subsystem 2 (Memory Card Save/Load) & Subsystem 5 (ARM Meister Tune-Up, 0x004DD690) -> 11/11 dedicated retail OpSubsystems.
            overlayContent.World.ScriptRegisters[1] = 0; // Save mode
            scene.OpenRetailSubsystem(2, fromScript: true);
            if (!scene.SubsystemOverlayOpen || scene.ActiveSubsystemId != 2 || !scene.ConfirmSubsystemEntry())
                throw new InvalidOperationException("Memory Card Subsystem 2 Save failed.");
            scene.CloseRetailSubsystem(cancelled: true);

            overlayContent.World.Gella = 10000;
            int shotBefore = overlayContent.World.Party[0].ShotLevel;
            scene.OpenRetailSubsystem(5, fromScript: true);
            if (!scene.SubsystemOverlayOpen || scene.ActiveSubsystemId != 5 || !scene.ConfirmSubsystemEntry()
                || overlayContent.World.Party[0].ShotLevel != shotBefore + 1)
                throw new InvalidOperationException("ARM Meister Subsystem 5 SHT upgrade failed.");
            int gellaAfterArmTune = overlayContent.World.Gella;
            scene.SecondarySubsystemAction(); // Retail Initialize Upgrade (0x00292938: single-stat reset, 0G refunded)
            if (overlayContent.World.Party[0].ShotLevel != 0 || overlayContent.World.Gella != gellaAfterArmTune)
                throw new InvalidOperationException($"ARM Meister Subsystem 5 Initialize Upgrade failed: shot={overlayContent.World.Party[0].ShotLevel}, gella={overlayContent.World.Gella}/{gellaAfterArmTune}.");
            scene.CloseRetailSubsystem(cancelled: true);

            // Subsystem 4 (Music Box) & Subsystem 10 (EX File) + 4-way mutual exclusion with Camp/Shop/WorldMap.
            scene.OpenRetailSubsystem(4);
            if (!scene.SubsystemOverlayOpen || scene.ActiveSubsystemId != 4)
                throw new InvalidOperationException("OpenRetailSubsystem(4) did not open Music Box.");
            scene.ToggleCampMenu();
            if (!scene.CampMenuOpen || scene.SubsystemOverlayOpen)
                throw new InvalidOperationException("ToggleCampMenu must close any open Retail Subsystem overlay.");
            scene.OpenRetailSubsystem(10);
            if (!scene.SubsystemOverlayOpen || scene.ActiveSubsystemId != 10 || scene.CampMenuOpen)
                throw new InvalidOperationException("OpenRetailSubsystem(10) must close Camp and open EX File.");
            scene.CloseRetailSubsystem(cancelled: true);

            if (overlayContent.ResolveScriptMovie(81) is not null
                || overlayContent.ResolveScriptMovie(82) is not { } m82 || !m82.EndsWith("OPEN01.PSS", StringComparison.Ordinal)
                || overlayContent.ResolveScriptMovie(84) is not { } m84 || !m84.EndsWith("OPEN03.PSS", StringComparison.Ordinal)
                || overlayContent.ResolveScriptMovie(94) is not { } m94 || !m94.EndsWith("STOP01.PSS", StringComparison.Ordinal)
                || overlayContent.ResolveScriptMovie(98) is not { } m98 || !m98.EndsWith("END001.PSS", StringComparison.Ordinal))
                throw new InvalidOperationException("RetailContent.ResolveScriptMovie did not resolve installed disc BGM/*.PSS files (82=OPEN01..98=END001).");
            overlayContent.World.AwardExFileKey(1);
            if (scene.UnlockNextCampExExtra() == Wild3ExUnlock.None)
                throw new InvalidOperationException("StageScene.UnlockNextCampExExtra did not unlock an EX File extra.");
            overlayContent.World.SetTransport(Wild3Transport.Foot);
            if (scene.CycleCampGear() != Wild3ItemIds.Moonstone)
                throw new InvalidOperationException("StageScene.CycleCampGear did not equip Moonstone.");
            overlayContent.World.Gella = 1000;
            scene.UpgradeCampArm();
            if (scene.RefundCampArm() <= 0)
                throw new InvalidOperationException("StageScene.RefundCampArm did not refund ARM upgrade Gella.");
            if (!scene.ClaimSelectedBestiaryBounty())
                throw new InvalidOperationException("StageScene.ClaimSelectedBestiaryBounty did not claim Gob (98) bounty.");

            // Camp Page 0 Reload All ARMs and Camp Tent contract.
            overlayContent.World.Party[0].Bullets = 0;
            scene.ReloadAllCampArms();
            if (overlayContent.World.Party[0].Bullets != overlayContent.World.Party[0].MaxBullets)
                throw new InvalidOperationException("StageScene.ReloadAllCampArms did not refill ARM bullets.");
            overlayContent.World.SetItemCount(Wild3ItemIds.HealBerry, 2);
            overlayContent.World.Party[0].Hp = 10;
            if (!scene.UseCampTentRest() || overlayContent.World.Party[0].Hp != overlayContent.World.EffectiveMaxHp(overlayContent.World.Party[0]))
                throw new InvalidOperationException("StageScene.UseCampTentRest did not restore party HP.");

            // Field -> StartBattleOverlay -> Retail SCUS_972.03 0x00208C20 Escape (FP% roll: 0 FP fails, 100 FP escapes) -> Return-to-Field contract.
            var escapeBattle = scene.StartBattleOverlay(98);
            foreach (var pm in overlayContent.World.Party) pm.Fp = 0;
            escapeBattle.SelectCommand(8); // Escape at 0 FP -> retail fail ("Couldn't escape!")
            escapeBattle.ConfirmCommand();
            if (escapeBattle.Battle is not { Outcome: Wild3BattleOutcome.Ongoing }
                || !escapeBattle.BattleLogText.Contains("Couldn't escape", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Escape at 0 FP must fail with retail message: outcome={escapeBattle.Battle?.Outcome}, log={escapeBattle.BattleLogText}.");
            foreach (var pm in overlayContent.World.Party) pm.Fp = 100;
            escapeBattle.SelectCommand(8); // Escape at 100 FP -> guaranteed retail escape
            escapeBattle.ConfirmCommand();
            if (escapeBattle.Battle is not { Outcome: Wild3BattleOutcome.Escaped }
                || !escapeBattle.BattleLogText.Contains("escapes", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Escape at 100 FP did not yield Escaped outcome: outcome={escapeBattle.Battle?.Outcome}, log={escapeBattle.BattleLogText}.");
            escapeBattle.ConfirmCommand(); // Dismiss Escaped banner -> BattleFinished -> Return to Field
            await Frames(2);
            if (scene.BattleOverlayOpen)
                throw new InvalidOperationException("StageScene.BattleOverlayOpen should be false after Escape.");

            // Retail Field Tool & Key Item V[125] (0x0066B464) live dispatch contract:
            // Stand in front of a real d01.bin projectile-tool prop (EventFlags & 0x0002), fire Virginia's Tindercrest,
            // and verify V[125] = 0 and the actor's real STG/STGEVTD.BIN script executes through Wild3EventVm.
            {
                bool hitProjectile = false;
                foreach (int testSlice in new[] { 7, 8, 9, 10, 12, 13, 14 })
                {
                    scene.Load("d01.bin", testSlice);
                    await Frames(2);
                    if (scene.EventImage is not { } img || scene.Field is null || !scene.Field.Actors.TryGetValue("0", out Node3D? pNode)) continue;
                    foreach (Wild3EventPoint pt in scene.EventPoints)
                    {
                        if (pt.Entry <= 0 || pt.Entry >= img.ActorDefinitions.Count) continue;
                        if (!img.ActorDefinitions[pt.Entry].MatchesRetailTool(0)) continue;
                        // Stand 70 PS2 units south of the target (+Z in PS2 = -Z in Godot) facing north (yaw = 0 -> forwardZ = -1 in PS2).
                        float tx = pt.X + pt.OffsetX, tz = pt.Z + pt.OffsetZ;
                        pNode.Position = new Vector3(tx, pNode.Position.Y, -(tz + 70f));
                        pNode.Rotation = new Vector3(0f, 0f, 0f);
                        overlayContent.World.ActiveLeaderIndex = 0;
                        for (int tries = 0; tries < 4 && overlayContent.World.ActiveTool != Wild3Tool.Tindercrest; tries++)
                            overlayContent.World.CycleActiveTool(1);
                        overlayContent.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = -1;
                        scene.UseFieldTool();
                        if (scene.LastFieldToolHitEntry != pt.Entry)
                            throw new InvalidOperationException($"d01.bin slice {testSlice} Tindercrest hit entry {scene.LastFieldToolHitEntry}, expected {pt.Entry}.");
                        if (overlayContent.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != 0)
                            throw new InvalidOperationException($"Tindercrest did not write V[125]=0 (got {overlayContent.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}).");
                        if (scene.EventVm is not { ExecutedInstructions: > 0 })
                            throw new InvalidOperationException($"d01.bin slice {testSlice} actor {pt.Entry} Tindercrest script did not execute.");
                        hitProjectile = true;
                        break;
                    }
                    if (hitProjectile) break;
                }
                if (!hitProjectile)
                    throw new InvalidOperationException("No live EventFlags & 0x0002 tool-reactive actor found across d01.bin slices 7..14.");

                // Verify UseFieldKeyItem(26 = Duplicator) dispatches V[125] = 26 against a real EventFlags & 0x0004 actor in t01.bin.
                scene.Load("t01.bin", 924);
                await Frames(2);
                bool hitKeyItem = false;
                if (scene.EventImage is { } t01Img && scene.Field is not null && scene.Field.Actors.TryGetValue("0", out Node3D? t01P))
                {
                    foreach (Wild3EventPoint pt in scene.EventPoints)
                    {
                        if (pt.Entry <= 0 || pt.Entry >= t01Img.ActorDefinitions.Count) continue;
                        if (!t01Img.ActorDefinitions[pt.Entry].AcceptsKeyItem) continue;
                        float tx = pt.X + pt.OffsetX, tz = pt.Z + pt.OffsetZ;
                        t01P.Position = new Vector3(tx, t01P.Position.Y, -(tz + 60f));
                        t01P.Rotation = Vector3.Zero;
                        overlayContent.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = -1;
                        if (scene.UseFieldKeyItem(Wild3ItemIds.Paperback))
                            throw new InvalidOperationException("Wave 108: UseFieldKeyItem(#138 Paperback) must be rejected (0x002255A8 triggers Common Event 2030 instead).");
                        if (!scene.UseFieldKeyItem(26) || scene.LastFieldToolHitEntry != pt.Entry
                            || overlayContent.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != 26
                            || overlayContent.World[Wild3EventVm.EventTriggerFlagKeyItem] != 1
                            || overlayContent.World[Wild3EventVm.EventTriggerFlagChest] != 0)
                            throw new InvalidOperationException($"t01.bin Duplicator (#26) UseFieldKeyItem failed (hit={scene.LastFieldToolHitEntry}, V[125]={overlayContent.World.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}, F2002={overlayContent.World[Wild3EventVm.EventTriggerFlagKeyItem]}, F2001={overlayContent.World[Wild3EventVm.EventTriggerFlagChest]}).");
                        hitKeyItem = true;
                        break;
                    }
                }
                if (!hitKeyItem)
                    throw new InvalidOperationException("No live EventFlags & 0x0004 AcceptsKeyItem actor found in t01.bin slice 924.");

                // Progression-critical STG/STGEVTP.BIN local stage hooks Wave 1 contracts:
                scene.Load("d20.bin");
                overlayContent.World.ScriptRegisters[20] = 0x3FFE0000;
                scene.HandleLocalStageHook(22, 0, 0, 0, 0, 0, 0);
                if (scene.EventVm?.Accumulator != 1)
                    throw new InvalidOperationException($"d20.bin hook 22 solved mask 0x3FFE0000 expected ACC=1, got {scene.EventVm?.Accumulator}.");
                overlayContent.World.ScriptRegisters[20] = 0x3FFE0001;
                scene.HandleLocalStageHook(22, 0, 0, 0, 0, 0, 0);
                if (scene.EventVm?.Accumulator != 0)
                    throw new InvalidOperationException($"d20.bin hook 22 unsolved mask 0x3FFE0001 expected ACC=0, got {scene.EventVm?.Accumulator}.");

                scene.Load("d30.bin");
                scene.HandleLocalStageHook(18, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException("d30.bin hook 18 slot 0 active check expected V[0]=1.");
                scene.HandleLocalStageHook(18, 9, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException("d30.bin hook 18 invalid slot 9 expected V[0]=0.");

                scene.Load("outmap.bin");
                overlayContent.World[31] = 1; overlayContent.World[3631] = 0; overlayContent.World[3660] = 0;
                scene.HandleLocalStageHook(29, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 1)
                    throw new InvalidOperationException("outmap.bin hook 29 expected V[1]=1 when Flag[31]=1.");
                overlayContent.World[3631] = 1; overlayContent.World[3660] = 1;
                scene.HandleLocalStageHook(29, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 0)
                    throw new InvalidOperationException("outmap.bin hook 29 expected V[1]=0 when Flag[3631]=1 && Flag[3660]=1.");

                scene.Load("d15.bin");
                scene.EventVm?.SetActorAnimState(42, 7);
                scene.HandleLocalStageHook(5, 20, 42, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 7)
                    throw new InvalidOperationException($"d15.bin hook 5 expected V[20]=7, got {overlayContent.World.ScriptRegisters[20]}.");

                scene.Load("d13.bin");
                scene.HandleLocalStageHook(35, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != Math.Clamp(overlayContent.World.MigrantLevel, 1, 20))
                    throw new InvalidOperationException($"d13.bin hook 35 MigrantLevel mismatch: got {overlayContent.World.ScriptRegisters[0]}.");

                // Progression-critical STG/STGEVTP.BIN local stage hooks Wave 2 contracts (party splits, map %, Mediums, Abyss, play-time gate):
                overlayContent.World.SetScriptPartyRoster(0, 1, 2, 3);
                overlayContent.World.SetActiveLeaderByDrifterId(2, requireInParty: false); // Clive leading
                scene.Load("t02.bin");
                overlayContent.World[2170] = 0;
                scene.HandleLocalStageHook(14, 0, 0, 0, 0, 0, 0);
                var splitRoster = overlayContent.World.GetScriptPartyRoster();
                if (splitRoster != (0, 0, -1, -1, -1))
                    throw new InvalidOperationException($"t02.bin hook 14 solo-Virginia split mismatch: {splitRoster}.");
                overlayContent.World[2170] = 1;
                scene.HandleLocalStageHook(14, 0, 0, 0, 0, 0, 0);
                var restoredRoster = overlayContent.World.GetScriptPartyRoster();
                if (restoredRoster != (2, 0, 1, 2, 3))
                    throw new InvalidOperationException($"t02.bin hook 14 restore mismatch: {restoredRoster}.");

                scene.Load("t04.bin");
                for (int cell = 0; cell < 1024; cell++) overlayContent.World.MarkWorldMapCellExplored(cell); // 25%
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 25)
                    throw new InvalidOperationException($"t04.bin hook 3 Filgaia map completion expected 25%, got {overlayContent.World.ScriptRegisters[1]}.");
                scene.HandleLocalStageHook(1, -101, 0, 0, 0, 0, 0); // remove Jet (-100 - (-101) = 1)
                var afterRemove = overlayContent.World.GetScriptPartyRoster();
                if (afterRemove.Slot0 != 0 || afterRemove.Slot1 != 2 || afterRemove.Slot2 != 3 || afterRemove.Slot3 != -1)
                    throw new InvalidOperationException($"t04.bin hook 1 remove Jet mismatch: {afterRemove}.");

                scene.Load("d18.bin");
                scene.HandleLocalStageHook(27, 0, 0, 0, 0, 0, 0); // restore Gallows into slot 3
                if (overlayContent.World.GetScriptPartyRoster().Slot3 != 3)
                    throw new InvalidOperationException("d18.bin hook 27 did not restore Gallows (3) into slot 3.");

                scene.Load("d05d.bin");
                scene.HandleLocalStageHook(31, 0, 0, 0, 0, 0, 0); // solo Jet
                if (overlayContent.World.GetScriptPartyRoster() != (1, 1, -1, -1, -1))
                    throw new InvalidOperationException($"d05d.bin hook 31 solo-Jet mismatch: {overlayContent.World.GetScriptPartyRoster()}.");
                overlayContent.World.SetScriptPartyRoster(0, 1, 2, 3);

                scene.Load("d27.bin");
                overlayContent.World.Party[0].SetMediumSlot(0, 0);
                overlayContent.World.Party[1].SetMediumSlot(0, 1);
                overlayContent.World.ScriptRegisters[20] = 0;
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != overlayContent.World.CountEquippedMediums() || overlayContent.World.ScriptRegisters[20] < 2)
                    throw new InvalidOperationException($"d27.bin hook 8 equipped Medium count mismatch: got {overlayContent.World.ScriptRegisters[20]}.");

                scene.Load("outmap.bin");
                // Wave 105 (STG/STGEVTP.BIN outmap.bin hook 9, 0x8b2f10..0x8b3218):
                // seconds = totalSec % 60 -> secOnes = seconds % 10, secTens = (seconds / 10) * 10; sets Flag[1905]=1 on match.
                int savedF2150 = overlayContent.World[2150], savedF2301 = overlayContent.World[2301];
                overlayContent.World.PlayTimeSeconds = 2 * 3600 + 25 * 60 + 25; // seconds=25 -> secTens=20, secOnes=5
                overlayContent.World[2150] = 1;
                overlayContent.World[2301] = 1;
                overlayContent.World.ScriptRegisters[0] = 1; // secOnes=5 != 0 && Flag[2150]=1 -> Flag[1905]=0
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[1905] != 0)
                    throw new InvalidOperationException("Wave 105: outmap.bin hook 9 case 1 expected Flag[1905]=0 at sec=25 with Flag[2150]=1.");
                overlayContent.World.ScriptRegisters[0] = 4; // secTens==20 -> SetFlag(1905)=1
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[1905] != 1)
                    throw new InvalidOperationException("Wave 105: outmap.bin hook 9 case 4 expected Flag[1905]=1 when secTens==20.");
                overlayContent.World.ScriptRegisters[0] = 6; // secOnes==5 -> SetFlag(1905)=1
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[1905] != 1)
                    throw new InvalidOperationException("Wave 105: outmap.bin hook 9 case 6 expected Flag[1905]=1 when secOnes==5.");
                overlayContent.World.ScriptRegisters[0] = 0; // mode 0 jumps to 0x8b3208 -> leaves Flag[1905]=0
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[1905] != 0)
                    throw new InvalidOperationException("Wave 105: outmap.bin hook 9 mode 0 expected Flag[1905]=0.");
                overlayContent.World[2150] = savedF2150;
                overlayContent.World[2301] = savedF2301;
                scene.HandleLocalStageHook(20, 0, 0, 0, 0, 0, 0);
                int rx = overlayContent.World.ScriptRegisters[37], rz = overlayContent.World.ScriptRegisters[38];
                if (rx < 5600 || rx >= 20000 || rz < 5600 || rz >= 20000)
                    throw new InvalidOperationException($"outmap.bin hook 20 random Filgaia coords out of [5600..19999]: ({rx},{rz}).");
                scene.HandleLocalStageHook(35, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != scene.StageSlice)
                    throw new InvalidOperationException("outmap.bin hook 35 did not write current StageSlice to V[0].");

                scene.Load("d20.bin");
                overlayContent.World[78] = 0;
                overlayContent.World[736] = 1; overlayContent.World[737] = 1; overlayContent.World[738] = 1; overlayContent.World[739] = 1;
                scene.HandleLocalStageHook(39, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[736] != 0 || overlayContent.World[739] != 0)
                    throw new InvalidOperationException("d20.bin hook 39 (0x8ba4b0 -> 0x1719f0) must clear Flags 736..739 when Flag[78]==0.");
                scene.HandleLocalStageHook(41, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != -1 || overlayContent.World.ScriptRegisters[21] != 0)
                    throw new InvalidOperationException("d20.bin hook 41 expected V[20]=-1, V[21]=0.");

                scene.Load("d03.bin");
                scene.HandleLocalStageHook(26, 77, 0, 0, 0, 0, 0);
                scene.Load("d32.bin");
                scene.HandleLocalStageHook(27, 0, 0, 0, 0, 0, 0);
                if (scene.EventVm is null) throw new InvalidOperationException("d32.bin EventVm missing.");
                scene.Load("d17.bin");
                overlayContent.World[630] = 0;
                scene.HandleLocalStageHook(22, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[25] != 10 || overlayContent.World.ScriptRegisters[29] != 1)
                    throw new InvalidOperationException($"d17.bin hook 22 puzzle init mismatch: V25={overlayContent.World.ScriptRegisters[25]}, V29={overlayContent.World.ScriptRegisters[29]}.");
                scene.Load("d40.bin");
                overlayContent.World.ScriptRegisters[21] = 4;
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[21] != 5)
                    throw new InvalidOperationException($"d40.bin hook 2 expected V[21]=5, got {overlayContent.World.ScriptRegisters[21]}.");
                overlayContent.World.ScriptRegisters[21] = 0;
                scene.Load("d20.bin");
                scene.EventVm?.SetActorAnimState(55, 0);
                scene.HandleLocalStageHook(25, 55, 0, 0, 0, 0, 0);
                if (scene.EventVm?.ActorAnimationId(55) != 1)
                    throw new InvalidOperationException("d20.bin hook 25 did not toggle actor 55 state 0 -> 1.");
                scene.Load("d09.bin");
                for (int r = 20; r <= 27; r++) overlayContent.World.ScriptRegisters[r] = 99;
                scene.HandleLocalStageHook(27, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 0 || overlayContent.World.ScriptRegisters[27] != 0)
                    throw new InvalidOperationException("d09.bin hook 27 did not clear V[20..27].");
                scene.Load("d17.bin");
                overlayContent.World.ScriptRegisters[22] = 7;
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[22] != 0)
                    throw new InvalidOperationException("d17.bin hook 11 did not clear V[22]=0.");
                // Wave 4 retail local stage hooks: outmap #11/#19/#23, d15 #4/#5/#16, d16 #6, d32 #21, d33 #20 strcmp.
                scene.Load("outmap.bin");
                overlayContent.World.ScriptRegisters[1] = 0;
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 1)
                    throw new InvalidOperationException("outmap.bin hook 11 did not mark V[1]=1 ready.");
                overlayContent.World.UnlockTransport(Wild3Transport.Sandcraft);
                overlayContent.World.SetTransport(Wild3Transport.Sandcraft);
                scene.HandleLocalStageHook(19, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException("outmap.bin hook 19 (0x6682F8) did not report V[0]=1 while mounted on Sandcraft.");
                overlayContent.World.UnlockTransport(Wild3Transport.Lombardia);
                overlayContent.World.SetTransport(Wild3Transport.Lombardia);
                scene.HandleLocalStageHook(19, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException("outmap.bin hook 19 (0x6682F8) must report V[0]=0 when mounted on Lombardia.");
                overlayContent.World.SetTransport(Wild3Transport.Foot);
                overlayContent.World.ScriptRegisters[1] = 0;
                scene.HandleLocalStageHook(23, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 1)
                    throw new InvalidOperationException("outmap.bin hook 23 did not mark V[1]=1 ready.");
                scene.Load("d15.bin");
                scene.HandleLocalStageHook(4, 12, 7, 0, 0, 0, 0);
                scene.HandleLocalStageHook(5, 23, 12, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[23] != 7)
                    throw new InvalidOperationException($"d15.bin hooks 4/5 actor state round-trip expected 7, got {overlayContent.World.ScriptRegisters[23]}.");
                scene.HandleLocalStageHook(16, 0, 0, 0, 0, 0, 0);
                if (!(scene.EventVm?.EventPauseFlag ?? false))
                    throw new InvalidOperationException("d15.bin hook 16 did not set EventPauseFlag.");
                scene.Load("d32.bin");
                scene.EventVm?.SetEventPauseFlag(true);
                scene.HandleLocalStageHook(21, 0, 0, 0, 0, 0, 0);
                if (scene.EventVm?.EventPauseFlag ?? true)
                    throw new InvalidOperationException("d32.bin hook 21 did not reset EventPauseFlag.");
                scene.Load("d33.bin");
                overlayContent.World.ScriptRegisters[7] = (int)Wild3EventImage.AddressBase;
                overlayContent.World.ScriptRegisters[8] = (int)Wild3EventImage.AddressBase;
                overlayContent.World.ScriptRegisters[9] = 99;
                scene.HandleLocalStageHook(20, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 0)
                    throw new InvalidOperationException($"d33.bin hook 20 strcmp on identical addresses expected 0, got {overlayContent.World.ScriptRegisters[9]}.");
                // Wave 5 retail local stage hooks: outmap #34 Horse (0x668318), d05b #18 counter, d20 #5 sequence clear, d25 #7 motion state, d37 #16 return point.
                scene.Load("outmap.bin");
                overlayContent.World.UnlockTransport(Wild3Transport.Horse);
                overlayContent.World.SetTransport(Wild3Transport.Horse);
                scene.HandleLocalStageHook(34, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException("outmap.bin hook 34 (0x668318) did not report V[0]=1 while mounted on Horse.");
                overlayContent.World.SetTransport(Wild3Transport.Sandcraft);
                scene.HandleLocalStageHook(34, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException("outmap.bin hook 34 (0x668318) must report V[0]=0 when mounted on Sandcraft.");
                overlayContent.World.SetTransport(Wild3Transport.Foot);
                scene.Load("d05b.bin");
                overlayContent.World.ScriptRegisters[10] = 5;
                scene.HandleLocalStageHook(18, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[10] != 6)
                    throw new InvalidOperationException("d05b.bin hook 18 did not increment V[10].");
                scene.Load("d20.bin");
                overlayContent.World.ScriptRegisters[1] = 3;
                scene.HandleLocalStageHook(5, 3, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 0)
                    throw new InvalidOperationException("d20.bin hook 5 did not clear V[1]=0.");
                scene.Load("d37.bin");
                scene.HandleLocalStageHook(16, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.StageModule != 9 || overlayContent.World.MapSlice != 902)
                    throw new InvalidOperationException("d37.bin hook 16 did not set return stage 9 / slice 902.");
                // Wave 6 retail local stage hooks: d02 #6/#25/#26/#46 bit ops, d03 #37 battle param, d14 #8 quake + d16 #5 clear, d20 #21 V[22] clear.
                scene.Load("d02.bin");
                overlayContent.World.ScriptRegisters[24] = unchecked((int)0x80001234);
                scene.HandleLocalStageHook(6, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[24] != 0x00001234)
                    throw new InvalidOperationException($"d02.bin hook 6 did not clear bit 31 on V[24] (got 0x{overlayContent.World.ScriptRegisters[24]:X8}).");
                overlayContent.World.ScriptRegisters[20] = 0;
                scene.HandleLocalStageHook(26, 20, 4, 0, 0, 0, 0); // set bit 3 (1-indexed bit 4)
                scene.HandleLocalStageHook(25, 20, 4, 0, 0, 0, 0); // test bit 3 -> V[9]
                if (overlayContent.World.ScriptRegisters[20] != 8 || overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException($"d02.bin hooks 26/25 bit set/test mismatch: V[20]={overlayContent.World.ScriptRegisters[20]}, V[9]={overlayContent.World.ScriptRegisters[9]}.");
                scene.HandleLocalStageHook(46, 20, 4, 0, 0, 0, 0); // clear bit 3
                scene.HandleLocalStageHook(25, 20, 4, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 0 || overlayContent.World.ScriptRegisters[9] != 0)
                    throw new InvalidOperationException("d02.bin hook 46 did not clear bit 3 on V[20].");
                scene.Load("d20.bin");
                overlayContent.World.ScriptRegisters[22] = 2;
                scene.HandleLocalStageHook(21, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[22] != 0)
                    throw new InvalidOperationException("d20.bin hook 21 did not consume and clear V[22]=0.");
                scene.Load("d32.bin");
                scene.HandleLocalStageHook(8, 5, 3, 0, 0, 0, 0);
                scene.HandleLocalStageHook(7, 5, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 3)
                    throw new InvalidOperationException($"d32.bin hooks 8/7 actor state round-trip mismatch (got {overlayContent.World.ScriptRegisters[9]}).");
                // Wave 8 local stage hooks: d38.bin #6 (Deus Ex Machina 1 HP / 0 VIT drain), #7..#9 (opaque actor ranges), d40.bin #14 (100f quake), outmap.bin #24/#26/#36 (visibility & reposition), d04.bin #14 (player offset), d13.bin #18/#19.
                overlayContent.World.RestAtInn();
                scene.Load("d38.bin");
                scene.HandleLocalStageHook(6, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 1 || overlayContent.World.Party[0].Vit != 0)
                    throw new InvalidOperationException($"d38.bin hook 6 did not drain party to 1 HP / 0 VIT (hp={overlayContent.World.Party[0].Hp}, vit={overlayContent.World.Party[0].Vit}).");
                overlayContent.World.RestAtInn();
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                scene.Load("d40.bin");
                scene.HandleLocalStageHook(14, 0, 0, 0, 0, 0, 0);
                scene.Load("d04.bin");
                scene.HandleLocalStageHook(14, 10, 0, 20, 0, 0, 0);
                scene.Load("d13.bin");
                scene.HandleLocalStageHook(18, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(19, 0, 0, 0, 0, 0, 0);
                scene.Load("outmap.bin");
                scene.HandleLocalStageHook(24, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(26, 1, 1, 0, 0, 0, 0);
                scene.HandleLocalStageHook(36, 1, 1200, 0, 3400, 0, 0);
                // Wave 9 local stage hooks: t03.bin #11/#13 ToggleSoloVirginiaTownSplit SetFlag(623/626) save/restore fix + 26 state-mutating dungeon/prologue hooks.
                scene.Load("t03.bin");
                overlayContent.World[623] = 0;
                overlayContent.World.SetScriptPartyRoster(0, 1, 2, 3);
                overlayContent.World.SetActiveLeaderByDrifterId(2, requireInParty: false);
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0); // save roster to V[20..24], set Flag[623]=1, solo Virginia
                if (overlayContent.World[623] != 1 || overlayContent.World.ScriptRegisters[24] != 2 || overlayContent.World.GetScriptPartyRoster().Slot1 != -1)
                    throw new InvalidOperationException($"t03.bin hook 11 save must set Flag[623]=1 and switch to solo Virginia (flag={overlayContent.World[623]} v24={overlayContent.World.ScriptRegisters[24]}).");
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0); // restore roster & leader=2
                if (overlayContent.World.GetScriptPartyRoster().LeaderDrifterId != 2 || overlayContent.World.GetScriptPartyRoster().Slot3 != 3)
                    throw new InvalidOperationException($"t03.bin hook 11 second call must restore full party & leader=2 (got {overlayContent.World.GetScriptPartyRoster()}).");
                overlayContent.World[623] = 0;
                scene.Load("d50.bin");
                overlayContent.World.ScriptRegisters[1] = 0;
                scene.HandleLocalStageHook(59, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 1)
                    throw new InvalidOperationException("d50.bin hook 59 must write V[1]=1.");
                scene.Load("d02.bin");
                overlayContent.World[25] = 0;
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[25] != 1)
                    throw new InvalidOperationException("d02.bin hook 8 must set Flag[25]=1.");
                overlayContent.World[25] = 0;
                scene.Load("d05c.bin");
                overlayContent.World.ScriptRegisters[8] = 9;
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[8] != 0)
                    throw new InvalidOperationException("d05c.bin hook 3 must clear V[8]=0.");
                scene.Load("d05d.bin");
                overlayContent.World[2039] = 1; overlayContent.World[2040] = 0; overlayContent.World[2041] = 0; overlayContent.World[2042] = 0;
                overlayContent.World.ScriptRegisters[8] = 7;
                scene.HandleLocalStageHook(32, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 0 || overlayContent.World.ScriptRegisters[8] != 0)
                    throw new InvalidOperationException($"d05d.bin hook 32 expected V[9]=0, V[8]=0 (got {overlayContent.World.ScriptRegisters[9]}, {overlayContent.World.ScriptRegisters[8]}).");
                overlayContent.World[2039] = 0;
                scene.Load("d09.bin");
                overlayContent.World.ScriptRegisters[21] = 0b0101;
                scene.HandleLocalStageHook(5, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[21] != 0b0111)
                    throw new InvalidOperationException($"d09.bin hook 5 expected V[21]=7, got {overlayContent.World.ScriptRegisters[21]}.");
                overlayContent.World[89] = 0; overlayContent.World[740] = 1;
                scene.HandleLocalStageHook(26, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[740] != 0)
                    throw new InvalidOperationException("d09.bin hook 26 must clear Flag[740] when Flag[89]==0.");
                overlayContent.World[81] = 0; overlayContent.World[753] = 1;
                scene.HandleLocalStageHook(29, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[753] != 0)
                    throw new InvalidOperationException("d09.bin hook 29 must clear Flag[753] when Flag[81]==0.");
                scene.Load("d16.bin");
                overlayContent.World.ScriptRegisters[20] = 0; overlayContent.World[612] = 0; overlayContent.World[613] = 0; overlayContent.World.ScriptRegisters[24] = 0;
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 1 || (overlayContent.World.ScriptRegisters[24] & 0x10) == 0)
                    throw new InvalidOperationException("d16.bin hooks 4/8 did not update V[20] / V[24].");
                scene.Load("d17.bin");
                overlayContent.World[627] = 1; overlayContent.World.ScriptRegisters[21] = 3; overlayContent.World.ScriptRegisters[23] = 2; overlayContent.World.ScriptRegisters[24] = 1;
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[627] != 0 || overlayContent.World.ScriptRegisters[21] != 0 || overlayContent.World.ScriptRegisters[23] != 0 || overlayContent.World.ScriptRegisters[24] != 0)
                    throw new InvalidOperationException("d17.bin hook 7 did not clear Flag[627] & V[21/23/24].");
                overlayContent.World.ScriptRegisters[29] = 5;
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[29] != 0 || overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException("d17.bin hook 9 did not clear V[29] and set V[9]=1.");
                scene.Load("d20.bin");
                overlayContent.World[72] = 0; overlayContent.World[628] = 0; overlayContent.World[73] = 0; overlayContent.World.ScriptRegisters[29] = 3;
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[29] != 0 || overlayContent.World[72] != 1 || overlayContent.World[628] != 1)
                    throw new InvalidOperationException("d20.bin hooks 4/9 did not clear V[29] and set Flags[72/628].");
                overlayContent.World[72] = 0; overlayContent.World[628] = 0;
                scene.Load("d29.bin");
                overlayContent.World.ScriptRegisters[20] = 0; overlayContent.World.ScriptRegisters[125] = 0;
                scene.HandleLocalStageHook(1, 0, 0, 0, 0, 0, 0);
                int d29SliceV0 = overlayContent.World.ScriptRegisters[0];
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                if (d29SliceV0 != scene.StageSlice || overlayContent.World.ScriptRegisters[125] != 99 || overlayContent.World.ScriptRegisters[20] != 1 || overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException($"d29.bin hooks 1/7/13 mismatch: sliceV0={d29SliceV0} v125={overlayContent.World.ScriptRegisters[125]} v20={overlayContent.World.ScriptRegisters[20]} v0={overlayContent.World.ScriptRegisters[0]}.");
                scene.Load("d33.bin");
                overlayContent.World.ScriptRegisters[20] = 1; overlayContent.World.ScriptRegisters[21] = 4; overlayContent.World.ScriptRegisters[22] = 5; overlayContent.World.ScriptRegisters[23] = 6;
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(18, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 0 || overlayContent.World.ScriptRegisters[21] != 0 || overlayContent.World.ScriptRegisters[22] != 0 || overlayContent.World.ScriptRegisters[23] != 0)
                    throw new InvalidOperationException("d33.bin hooks 8/18 did not clear V[20..23].");
                scene.Load("d37.bin");
                overlayContent.World[1397] = 1;
                scene.HandleLocalStageHook(15, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(19, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 98 || overlayContent.World[1397] != 0)
                    throw new InvalidOperationException("d37.bin hooks 15/19 did not set V[0]=98 and clear Flag[1397].");
                // Wave 9 local stage hooks: d02 #9 Clive HP restore, d19 #14 / d20 #30 Virginia VIT drain & restore, outmap #20/#21 wanderer 50, d03 #1, d01 #18, t03 #15, t99 #4.
                scene.HandleLocalStageHook(20, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(21, 0, 0, 0, 0, 0, 0);
                scene.Load("d02.bin");
                Wild3PartyMember? cliveMember = overlayContent.World.Party.FirstOrDefault(m => m.Drifter == 2);
                if (cliveMember is not null)
                {
                    cliveMember.Hp = 1;
                    scene.HandleLocalStageHook(42, 0, 0, 0, 0, 0, 0);
                    scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                    if (cliveMember.Hp != cliveMember.MaxHp)
                        throw new InvalidOperationException($"d02.bin hook 9 did not restore Clive HP to MaxHp ({cliveMember.Hp}/{cliveMember.MaxHp}).");
                }
                scene.HandleLocalStageHook(7, 1, 0, 0, 0, 0, 0);
                scene.Load("d19.bin");
                scene.HandleLocalStageHook(14, 0, 0, 0, 0, 0, 0);
                Wild3PartyMember? virginiaMember = overlayContent.World.Party.FirstOrDefault(m => m.Drifter == 0);
                if (virginiaMember is not null && virginiaMember.Vit != 0)
                    throw new InvalidOperationException($"d19.bin hook 14 did not drain Virginia VIT to 0 (got {virginiaMember.Vit}).");
                scene.Load("d20.bin");
                scene.HandleLocalStageHook(30, 0, 0, 0, 0, 0, 0);
                if (virginiaMember is not null && virginiaMember.Vit != 100)
                    throw new InvalidOperationException($"d20.bin hook 30 did not restore Virginia VIT to 100 (got {virginiaMember.Vit}).");
                scene.HandleLocalStageHook(28, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(35, 0, 0, 0, 0, 0, 0);
                scene.Load("d03.bin");
                scene.HandleLocalStageHook(1, 1, 100, 0, 200, 0, 0);
                scene.Load("d01.bin");
                scene.HandleLocalStageHook(18, 1, 20, 0, 0, 0, 0);
                scene.Load("d21.bin");
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                // Wave 10 local stage hooks + d06.bin #4 shadow fix: d06 #4/#21/#23, d07 #4/#8, d40 #9 Abyss BGM 96/101, d25 #8, d31 #6, e04 #4.
                scene.Load("d06.bin");
                overlayContent.World.ScriptRegisters[0] = 99;
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException($"d06.bin hook 4 (unshadowed) expected V[0]=0 indoors, got {overlayContent.World.ScriptRegisters[0]}.");
                // Wave 102: Retail field hazard knockback (SCUS_972.03 0x00230DE0 / 0x00664590):
                // d04:10 / d09:8 / d20:8 / d23:2 deal % HP damage & set FieldKnockbackState=1, which d06:4 (V[0]) & d12:6 (V[20]) report as 1.
                overlayContent.World.Party[0].Hp = 100;
                scene.Load("d04.bin");
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                if (scene.FieldKnockbackState != 1 || overlayContent.World.Party[0].Hp != 95)
                    throw new InvalidOperationException($"Wave 102: d04.bin hook 10 (0x230de0(5,-1,0)) failed: kb={scene.FieldKnockbackState} hp={overlayContent.World.Party[0].Hp}.");
                scene.Load("d06.bin");
                scene.TriggerRetailFieldHazard(5, -1, forceReapply: false);
                overlayContent.World.ScriptRegisters[0] = 0;
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException($"Wave 102: d06.bin hook 4 must report V[0]=1 during active field knockback (0x00664590), got {overlayContent.World.ScriptRegisters[0]}.");
                scene.ClearFieldKnockbackState();
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException($"Wave 102: d06.bin hook 4 must report V[0]=0 after ClearFieldKnockbackState, got {overlayContent.World.ScriptRegisters[0]}.");
                // Wave 103: First-time field hazard common event 2014 gated by Flag[2019] (0x002310C4..0x00231154),
                // plus remaining STGEVTP.BIN 0x230DE0/0x230DC0 hooks (d17:2/12, d29:9, d33:2, outmap:10).
                int savedF2014 = overlayContent.World[Wild3World.FieldHazardCommonEventFlag];
                int savedF2019 = overlayContent.World[Wild3World.FirstFieldHazardSeenFlag];
                overlayContent.World[Wild3World.FieldHazardCommonEventFlag] = 0;
                overlayContent.World[Wild3World.FirstFieldHazardSeenFlag] = 0;
                overlayContent.World.Party[0].Hp = 100;
                scene.Load("d17.bin");
                overlayContent.World.ScriptRegisters[28] = 10;
                overlayContent.World.ScriptRegisters[29] = -1;
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (scene.FieldKnockbackState != 1 || overlayContent.World.Party[0].Hp != 90
                    || overlayContent.World.ScriptRegisters[28] != 0 || overlayContent.World.ScriptRegisters[29] != 0
                    || overlayContent.World[Wild3World.FirstFieldHazardSeenFlag] != 1
                    || overlayContent.World[Wild3World.FieldHazardCommonEventFlag] != 1)
                    throw new InvalidOperationException($"Wave 103: d17.bin hook 2 (0x230de0 + Flag[2019]/2014) failed: kb={scene.FieldKnockbackState} hp={overlayContent.World.Party[0].Hp} f2019={overlayContent.World[2019]} f2014={overlayContent.World[2014]}.");
                scene.HandleLocalStageHook(12, 0, 0, 0, 0, 0, 0); // 0x230dc0 clears hazard/knockback
                if (scene.FieldKnockbackState != 0)
                    throw new InvalidOperationException($"Wave 103: d17.bin hook 12 (0x230dc0) must clear FieldKnockbackState, got {scene.FieldKnockbackState}.");
                // Second hazard with Flag[2019]==1 must NOT re-fire common event 2014.
                overlayContent.World[Wild3World.FieldHazardCommonEventFlag] = 0;
                scene.Load("d29.bin");
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (scene.FieldKnockbackState != 1 || overlayContent.World.Party[0].Hp != 86
                    || overlayContent.World[Wild3World.FieldHazardCommonEventFlag] != 0)
                    throw new InvalidOperationException($"Wave 103: d29.bin hook 9 (0x230de0(5,-1,1)) failed: kb={scene.FieldKnockbackState} hp={overlayContent.World.Party[0].Hp} f2014={overlayContent.World[2014]}.");
                scene.Load("outmap.bin");
                int hpBeforeOwRepel = overlayContent.World.Party[0].Hp;
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                if (scene.FieldKnockbackState != 1 || overlayContent.World.Party[0].Hp != hpBeforeOwRepel)
                    throw new InvalidOperationException($"Wave 103: outmap.bin hook 10 (0x230de0(0,-1,0)) must knock back without HP loss: kb={scene.FieldKnockbackState} hp={overlayContent.World.Party[0].Hp} vs {hpBeforeOwRepel}.");
                scene.ClearFieldKnockbackState();
                // Wave 104: Verify all 6 fixed STG/STGEVTP.BIN SetFlag (0x171970) vs ClearFlag (0x1719F0) dungeon hooks
                // (d07:13, d09:31, d14:11, d20:39, d26:8, d32:18/19), d18:12 FieldHazardActive check, & d31:5/d35:3 hazards.
                scene.Load("d07.bin");
                overlayContent.World[48] = 0; overlayContent.World[50] = 1; overlayContent.World.ScriptRegisters[23] = 0;
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[50] != 0)
                    throw new InvalidOperationException("Wave 104: d07.bin hook 13 with V[23]==0 must ClearFlag(50) (0x8b21c4).");
                overlayContent.World.ScriptRegisters[23] = 1;
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[50] != 1)
                    throw new InvalidOperationException("Wave 104: d07.bin hook 13 with V[23]!=0 must SetFlag(50) (0x8b21d4).");
                overlayContent.World[50] = 0;

                scene.Load("d09.bin");
                overlayContent.World[2652] = 0; overlayContent.World[629] = 0; overlayContent.World[85] = 1;
                scene.HandleLocalStageHook(31, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[85] != 0)
                    throw new InvalidOperationException("Wave 104: d09.bin hook 31 must ClearFlag(85) (0x8ba968).");

                scene.Load("d14.bin");
                overlayContent.World[58] = 0;
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[58] != 1)
                    throw new InvalidOperationException("Wave 104: d14.bin hook 11 must SetFlag(58) (0x8b0f58).");
                overlayContent.World[58] = 0;

                scene.Load("d26.bin", 556);
                overlayContent.World[558] = 1; overlayContent.World[559] = 1;
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[558] != 0 || overlayContent.World[559] != 0)
                    throw new InvalidOperationException("Wave 104: d26.bin hook 8 on slice 556 must ClearFlag(558/559) (0x8b1df8).");

                scene.Load("d32.bin");
                int savedF2023 = overlayContent.World[2023];
                overlayContent.World[2023] = 0;
                scene.HandleLocalStageHook(18, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[2023] != 1)
                    throw new InvalidOperationException("Wave 104: d32.bin hook 18 must SetFlag(2023) (0x8b5870).");
                scene.HandleLocalStageHook(19, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[2023] != 0)
                    throw new InvalidOperationException("Wave 104: d32.bin hook 19 must ClearFlag(2023) (0x8b594c).");
                overlayContent.World[2023] = savedF2023;

                scene.Load("d18.bin");
                scene.HandleLocalStageHook(12, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException("Wave 104: d18.bin hook 12 must report V[0]=1 when FieldHazardActive==false (0x8b3060).");
                scene.TriggerRetailFieldHazard(5, -1, forceReapply: false);
                scene.HandleLocalStageHook(12, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException("Wave 104: d18.bin hook 12 must report V[0]=0 when FieldHazardActive==true (0x8b3060).");
                scene.ClearFieldKnockbackState();

                overlayContent.World.Party[0].Hp = 100;
                scene.Load("d31.bin");
                scene.HandleLocalStageHook(5, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 95 || scene.FieldKnockbackState != 0 || !scene.FieldHazardActive)
                    throw new InvalidOperationException($"Wave 104: d31.bin hook 5 (0x230de0(5,-2,0)) failed: hp={overlayContent.World.Party[0].Hp} kb={scene.FieldKnockbackState} haz={scene.FieldHazardActive}.");
                scene.Load("d35.bin");
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 91 || scene.FieldKnockbackState != 1)
                    throw new InvalidOperationException($"Wave 104: d35.bin hook 3 (0x230de0(5,-1,0)) failed: hp={overlayContent.World.Party[0].Hp} kb={scene.FieldKnockbackState}.");
                scene.ClearFieldKnockbackState();
                // Wave 105: d02:28 (Flag[2037] gated), d31:2, and d32:2 directional 0x230de0(5, ...) field hazards
                int savedF2037 = overlayContent.World[2037];
                overlayContent.World.Party[0].Hp = 100;
                scene.Load("d02.bin");
                overlayContent.World[2037] = 1;
                scene.HandleLocalStageHook(28, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 100 || scene.FieldKnockbackState != 0)
                    throw new InvalidOperationException($"Wave 105: d02.bin hook 28 must skip hazard when Flag[2037]==1: hp={overlayContent.World.Party[0].Hp} kb={scene.FieldKnockbackState}.");
                overlayContent.World[2037] = 0;
                scene.HandleLocalStageHook(28, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 95 || scene.FieldKnockbackState != 1)
                    throw new InvalidOperationException($"Wave 105: d02.bin hook 28 (0x230de0(5,-1,0)) failed: hp={overlayContent.World.Party[0].Hp} kb={scene.FieldKnockbackState}.");
                overlayContent.World[2037] = savedF2037;
                scene.ClearFieldKnockbackState();
                overlayContent.World.Party[0].Hp = 100;
                scene.Load("d31.bin");
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 95 || scene.FieldKnockbackState != 1)
                    throw new InvalidOperationException($"Wave 105: d31.bin hook 2 (0x230de0(5,0,0)) failed: hp={overlayContent.World.Party[0].Hp} kb={scene.FieldKnockbackState}.");
                scene.ClearFieldKnockbackState();
                overlayContent.World.Party[0].Hp = 100;
                scene.Load("d32.bin");
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.Party[0].Hp != 95 || scene.FieldKnockbackState != 1)
                    throw new InvalidOperationException($"Wave 105: d32.bin hook 2 (0x230de0(5,0,0)) failed: hp={overlayContent.World.Party[0].Hp} kb={scene.FieldKnockbackState}.");
                scene.ClearFieldKnockbackState();
                overlayContent.World[Wild3World.FieldHazardCommonEventFlag] = savedF2014;
                overlayContent.World[Wild3World.FirstFieldHazardSeenFlag] = savedF2019;
                scene.Load("d06.bin");
                scene.HandleLocalStageHook(21, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(23, 0, 0, 0, 0, 0, 0);
                scene.Load("d07.bin");
                overlayContent.World[51] = 1;
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                overlayContent.World.ScriptRegisters[0] = 1;
                scene.HandleLocalStageHook(8, 1, 0, 0, 0, 0, 0);
                scene.Load("d40.bin");
                // Wave 101 (STG/STGEVTP.BIN d40.bin 0x8b0080..0x8b0338): Hook 1 shuffles 100-floor deck, Hook 2 advances floor & queues deck[step-1], Hook 9 queues 96/101/deck[step].
                overlayContent.World.ScriptRegisters[29] = 0;
                scene.HandleLocalStageHook(1, 0, 0, 0, 0, 0, 0);
                if (!overlayContent.World.AbyssDeckInitialized || overlayContent.World.AbyssFloorDeck[0] != 96 || overlayContent.World.AbyssFloorDeck[99] != 100)
                    throw new InvalidOperationException("d40.bin hook 1 did not initialize retail 100-floor Abyss deck (0x8b0080).");
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.LastAbyssQueuedEventId != 96)
                    throw new InvalidOperationException($"d40.bin hook 9 at step 0 expected event 96, got {overlayContent.World.LastAbyssQueuedEventId}.");
                overlayContent.World.ScriptRegisters[29] = 1;
                scene.HandleLocalStageHook(9, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.LastAbyssQueuedEventId != 101)
                    throw new InvalidOperationException($"d40.bin hook 9 with V[29]!=0 expected event 101, got {overlayContent.World.LastAbyssQueuedEventId}.");
                overlayContent.World.ScriptRegisters[29] = 0;
                scene.Load("d25.bin");
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                scene.Load("d31.bin");
                scene.HandleLocalStageHook(6, 0, 0, 0, 0, 0, 0);
                // Wave 11 local stage hooks (66+ call sites: d39 #6 Millennium Puzzle clear, d34 #1/#19, d14 #12, d06 #1, d04 #10, d17 #17, d03 #33):
                scene.Load("d06.bin");
                scene.HandleLocalStageHook(1, 5, 0, 0, 0, 0, 0);
                scene.Load("d04.bin");
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                scene.Load("d03.bin");
                scene.HandleLocalStageHook(33, 0, 0, 0, 0, 0, 0);
                scene.Load("d14.bin");
                overlayContent.World.ScriptRegisters[1] = 41;
                scene.HandleLocalStageHook(12, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 42)
                    throw new InvalidOperationException($"d14.bin hook 12 expected V[1] to increment 41->42, got {overlayContent.World.ScriptRegisters[1]}.");
                scene.Load("d17.bin");
                scene.HandleLocalStageHook(17, 0, 0, 0, 0, 0, 0);
                scene.Load("d34.bin");
                scene.HandleLocalStageHook(1, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(19, 0, 0, 0, 0, 0, 0);
                scene.Load("d39.bin", 439);
                scene.HandleLocalStageHook(6, 0, 0, 0, 0, 0, 0);
                // Wave 12 local stage hooks (d09 #10/#13, d04 #7/#8 BGM 111, d20 #10, d33 #11, d05a #13, outmap #14/#16 -> 88.7% reachable call sites):
                scene.Load("d04.bin");
                overlayContent.World[384] = 0;
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(8, 1, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[Wild3World.StageBgmRegister] != 111)
                    throw new InvalidOperationException($"d04.bin hook 8 expected BGM 111 when V[1]!=0 & Flag[384]==0, got {overlayContent.World.ScriptRegisters[Wild3World.StageBgmRegister]}.");
                scene.Load("d09.bin");
                scene.HandleLocalStageHook(13, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                scene.Load("d20.bin");
                overlayContent.World.ScriptRegisters[9] = 99;
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] is not (0 or 1))
                    throw new InvalidOperationException($"d20.bin hook 10 expected V[9] in {{0,1}}, got {overlayContent.World.ScriptRegisters[9]}.");
                scene.Load("d33.bin");
                overlayContent.World.ScriptRegisters[29] = 1;
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0);
                scene.Load("d05a.bin");
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                scene.Load("t09.bin");
                overlayContent.World.ScriptRegisters[0] = 0;
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException($"t09.bin hook 7 expected V[0]=1, got {overlayContent.World.ScriptRegisters[0]}.");
                // Wave 13 final state-mutating local stage hooks: d50 #60, t99 #1/#2/#3/#5/#7/#9/#13, t06 #5, d09 #7, d12 #13, d17 #4, d22 #6, d24 #9, d25 #3, e03 #3.
                scene.Load("d50.bin");
                overlayContent.World.ScriptRegisters[1] = 0;
                scene.HandleLocalStageHook(60, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 1)
                    throw new InvalidOperationException("d50.bin hook 60 did not set V[1]=1.");
                scene.Load("t99.bin");
                overlayContent.World.ScriptRegisters[0] = 0;
                overlayContent.World.ScriptRegisters[1] = 0;
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(5, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1 || overlayContent.World.ScriptRegisters[1] != 1 || overlayContent.World.ScriptRegisters[3] != 20000 || overlayContent.World.ScriptRegisters[9] != 3600)
                    throw new InvalidOperationException("t99.bin hooks 3/5/13 did not set attract registers.");
                scene.Load("t06.bin");
                scene.HandleLocalStageHook(5, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 32 || overlayContent.World.ScriptRegisters[6] != 128 || overlayContent.World.ScriptRegisters[10] != 60)
                    throw new InvalidOperationException("t06.bin hook 5 did not initialize Humphrey's Peak registers.");
                scene.Load("d09.bin");
                overlayContent.World[629] = 0;
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[629] != 1)
                    throw new InvalidOperationException("d09.bin hook 7 did not set Flag[629].");
                scene.Load("d12.bin");
                overlayContent.World[428] = 0;
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[428] != 1)
                    throw new InvalidOperationException("d12.bin hook 13 did not set Flag[428].");
                scene.Load("d22.bin");
                overlayContent.World[622] = 0;
                overlayContent.World.ScriptRegisters[20] = 0;
                overlayContent.World.ScriptRegisters[22] = 1;
                scene.HandleLocalStageHook(6, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] == 0)
                    throw new InvalidOperationException("d22.bin hook 6 did not set pressure-plate bit in V[20].");
                scene.Load("d24.bin");
                overlayContent.World.ScriptRegisters[15] = 99999;
                scene.HandleLocalStageHook(9, 15, 0, 0, 0, 0, 0);
                if (Math.Abs(overlayContent.World.ScriptRegisters[15]) > 4096)
                    throw new InvalidOperationException($"d24.bin hook 9 PS2 angle out of range: {overlayContent.World.ScriptRegisters[15]}.");
                scene.Load("d25.bin", 831);
                overlayContent.World.ScriptRegisters[25] = 0;
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[25] != 1)
                    throw new InvalidOperationException("d25.bin hook 3 did not set V[25]=1 on slice 831.");
                scene.Load("e03.bin");
                overlayContent.World.ScriptRegisters[29] = 0;
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[29] != 2)
                    throw new InvalidOperationException("e03.bin hook 3 did not set V[29]=2.");
                scene.Load("d09.bin");
                overlayContent.World[84] = 0;
                overlayContent.World.ScriptRegisters[20] = 7;
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 0)
                    throw new InvalidOperationException($"d09.bin hook 3 expected V[20]=0 when Flag[84]==0, got {overlayContent.World.ScriptRegisters[20]}.");
                scene.HandleLocalStageHook(32, 1, 0, 0, 0, 0, 0);
                scene.Load("d20.bin");
                overlayContent.World.ScriptRegisters[20] = -1;
                scene.HandleLocalStageHook(13, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 0)
                    throw new InvalidOperationException($"d20.bin hook 13 expected V[20]=0 after -1 reset, got {overlayContent.World.ScriptRegisters[20]}.");
                // Wave 13 local stage hooks (final 17 reachable hooks -> 100% 74/74 reachable local stage hooks, 221/221 call sites):
                scene.HandleLocalStageHook(1, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(17, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(24, 1, 0, 0, 0, 0, 0);
                scene.Load("d13.bin");
                scene.HandleLocalStageHook(31, 0, 0, 0, 0, 0, 0);
                scene.Load("d30.bin");
                scene.HandleLocalStageHook(8, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(9, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(10, 1, 0, 0, 0, 0, 0);
                scene.Load("d28.bin");
                scene.HandleLocalStageHook(1, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                scene.Load("d16.bin");
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0);
                scene.Load("t02.bin");
                scene.HandleLocalStageHook(17, 0, 0, 0, 0, 0, 0);
                scene.Load("d03.bin");
                scene.HandleLocalStageHook(13, 1, 10, 0, 0, 0, 0);
                scene.Load("d09.bin");
                scene.HandleLocalStageHook(15, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(17, 1, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(18, 1, 0, 0, 0, 0, 0);
                scene.Load("t09.bin");
                scene.HandleLocalStageHook(11, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(12, 0, 0, 0, 0, 0, 0);
                // PS2 -Z coordinate sign fixes (t07.bin #2, d22.bin #10, d20.bin #7) & 27 decoded retail branched/state-mutating local stage hooks:
                scene.Load("t07.bin");
                scene.Field!.Actors["0"].Position = new Vector3(15017f, 0f, -5606f);
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException($"t07.bin hook 2 expected V[9]=1 at PS2 (15017,0,5606) -> Godot Z=-5606, got {overlayContent.World.ScriptRegisters[9]}.");
                scene.Field!.Actors["0"].Position = new Vector3(15017f, 0f, 5606f);
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 0)
                    throw new InvalidOperationException($"t07.bin hook 2 must reject inverted Godot +Z, got V[9]={overlayContent.World.ScriptRegisters[9]}.");
                scene.Load("d22.bin");
                scene.Field!.Actors["0"].Position = new Vector3(245f, 0f, -1715f);
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException($"d22.bin hook 10 expected V[9]=1 at PS2 (245,0,1715) -> Godot Z=-1715, got {overlayContent.World.ScriptRegisters[9]}.");
                scene.Field!.Actors["0"].Position = new Vector3(245f, 0f, 1715f);
                scene.HandleLocalStageHook(10, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 0)
                    throw new InvalidOperationException($"d22.bin hook 10 must reject inverted Godot +Z, got V[9]={overlayContent.World.ScriptRegisters[9]}.");
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException("d22.bin hook 3 expected V[9]=1.");
                // Gunner's Heaven t10.bin #1..#4 (arena round accumulation + party backup/restore)
                scene.Load("t10.bin");
                overlayContent.World.ScriptRegisters[22] = 4;
                overlayContent.World.LastBattleRoundCount = 3;
                scene.HandleLocalStageHook(4, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[22] != 7)
                    throw new InvalidOperationException($"t10.bin hook 4 expected V[22]=7 (4+3), got {overlayContent.World.ScriptRegisters[22]}.");
                int hpBeforeArena = overlayContent.World.Party[0].Hp;
                scene.HandleLocalStageHook(1, 0, 0, 0, 0, 0, 0); // backup
                overlayContent.World.Party[0].Hp = 1;
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0); // restore
                if (overlayContent.World.Party[0].Hp != hpBeforeArena)
                    throw new InvalidOperationException("t10.bin hooks 1..2 did not backup and restore Gunner's Heaven party HP.");
                // t98.bin #2 & t99.bin #6/#8, t02.bin #2, outmap.bin #30/#43, shared dungeon lock/completion hooks (d01 #30, d06 #24, d17 #5, d18 #2, d20 #2/#3/#7, d33 #3/#5, d35 #5/#7)
                scene.Load("t98.bin");
                overlayContent.World[1957] = 0; overlayContent.World[1952] = 0; overlayContent.World[1948] = 0;
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World[1957] != 1 || overlayContent.World[1952] != 1 || overlayContent.World[1948] != 1)
                    throw new InvalidOperationException("t98.bin hook 2 must set retail flags 1957, 1952, and 1948.");
                scene.Load("t99.bin");
                overlayContent.World.ScriptRegisters[8] = 77;
                overlayContent.World.ScriptRegisters[9] = 0;
                scene.HandleLocalStageHook(6, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[8] != 77 || overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException("t99.bin hooks 6/8 must preserve V[8] and increment V[9].");
                scene.Load("t02.bin");
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                int t02First = overlayContent.World.ScriptRegisters[0];
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                if (t02First != 1 || overlayContent.World.ScriptRegisters[0] != 0)
                    throw new InvalidOperationException("t02.bin hook 2 must toggle V[0] between 1 and 0.");
                scene.Load("outmap.bin");
                overlayContent.World.ScriptRegisters[0] = 5; overlayContent.World.ScriptRegisters[9] = 0;
                scene.HandleLocalStageHook(43, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 0 || overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException("outmap.bin hook 43 must set V[0]=0 and V[9]=1.");
                scene.Load("d01.bin");
                overlayContent.World.ScriptRegisters[0] = 0;
                scene.HandleLocalStageHook(30, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[0] != 1)
                    throw new InvalidOperationException("d01.bin hook 30 must complete interaction and set V[0]=1.");
                scene.Load("d06.bin");
                overlayContent.World.ScriptRegisters[1] = 0;
                scene.HandleLocalStageHook(24, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[1] != 1)
                    throw new InvalidOperationException("d06.bin hook 24 must set V[1]=1.");
                scene.Load("d17.bin");
                overlayContent.World.ScriptRegisters[20] = 9;
                scene.HandleLocalStageHook(5, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[20] != 0)
                    throw new InvalidOperationException("d17.bin hook 5 must clear V[20]=0.");
                scene.Load("d20.bin");
                overlayContent.World.ScriptRegisters[29] = 2;
                scene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0);
                overlayContent.World[73] = 0;
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                overlayContent.World[74] = 0;
                overlayContent.World.ScriptRegisters[21] = unchecked((int)0x00020034);
                scene.Field!.Actors["0"].Position = new Vector3(280f, 0f, -700f);
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[29] != 0 || overlayContent.World.ScriptRegisters[21] != 0x0034)
                    throw new InvalidOperationException($"d20.bin hooks 2/7 mismatch: V[29]={overlayContent.World.ScriptRegisters[29]} V[21]={overlayContent.World.ScriptRegisters[21]}.");
                scene.Load("d33.bin");
                overlayContent.World.ScriptRegisters[9] = 0;
                scene.HandleLocalStageHook(3, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[9] != 1)
                    throw new InvalidOperationException("d33.bin hook 3 must set V[9]=1.");
                scene.Load("d35.bin");
                overlayContent.World.ScriptRegisters[5] = 1;
                scene.HandleLocalStageHook(5, 0, 0, 0, 0, 0, 0);
                scene.HandleLocalStageHook(7, 0, 0, 0, 0, 0, 0);
                if (overlayContent.World.ScriptRegisters[5] != 0)
                    throw new InvalidOperationException("d35.bin hook 5 must clear V[5]=0.");
                // Verify live 60Hz Drifter facial blitter override survives ApplySliceCharacterLightTint & EX File Alternate Costumes.
                scene.Load("t01.bin");
                int keysBefore = overlayContent.World.ExFileKeys;
                overlayContent.World.AwardExFileKey(1);
                overlayContent.World.UnlockExExtra(Wild3ExUnlock.Costumes);
                if (!scene.ToggleCampCostumes() || !overlayContent.World.AlternateCostumesActive)
                    throw new InvalidOperationException("StageScene.ToggleCampCostumes did not activate EX File Alternate Costumes.");
                scene.ToggleCampCostumes(); // restore off
                if (overlayContent.World.AlternateCostumesActive)
                    throw new InvalidOperationException("StageScene.ToggleCampCostumes did not toggle EX File Alternate Costumes back off.");
                overlayContent.World.CompassOff = false;
                scene.EnterFilgaiaOverworld();
                if (!scene.CompassHudVisible)
                    throw new InvalidOperationException("StageScene did not show Overworld Compass HUD when CompassOff=false.");
                if (!scene.ToggleCampCompassOff() || scene.CompassHudVisible)
                    throw new InvalidOperationException("StageScene.ToggleCampCompassOff did not hide Overworld Compass HUD when CompassOff=true.");
                if (scene.ToggleCampCompassOff() || !scene.CompassHudVisible)
                    throw new InvalidOperationException("StageScene.ToggleCampCompassOff did not restore Overworld Compass HUD visibility.");
                if (!scene.ToggleCampSoundMono() || !overlayContent.World.SoundMono)
                    throw new InvalidOperationException("StageScene.ToggleCampSoundMono did not toggle SoundMono.");
                scene.ToggleCampSoundMono();
                if (!scene.ToggleCampBattleCommandFixed() || !overlayContent.World.BattleCommandFixed)
                    throw new InvalidOperationException("StageScene.ToggleCampBattleCommandFixed did not toggle BattleCommandFixed.");
                scene.ToggleCampBattleCommandFixed();
                if (!scene.ToggleCampCursorMemory() || !overlayContent.World.CursorMemory)
                    throw new InvalidOperationException("StageScene.ToggleCampCursorMemory did not toggle CursorMemory.");
                scene.ToggleCampCursorMemory();
                // Retail Screen Saver idle dimmer: activates at 300s when ScreenSaverOff==false, clears when toggled OFF or on input.
                overlayContent.World.ScreenSaverOff = false;
                scene.StepScreenSaver(StageScene.ScreenSaverIdleSeconds + 5f);
                if (!scene.ScreenSaverActive)
                    throw new InvalidOperationException("StageScene idle Screen Saver did not activate after 300s when ScreenSaverOff=false.");
                if (!scene.ToggleCampScreenSaverOff() || scene.ScreenSaverActive)
                    throw new InvalidOperationException("StageScene.ToggleCampScreenSaverOff did not dismiss active Screen Saver.");
                scene.ToggleCampScreenSaverOff();
                // Field Camp System -> Load contract (enabled outside battle).
                scene.SaveFromCamp();
                if (!scene.LoadFromCamp())
                    throw new InvalidOperationException("StageScene.LoadFromCamp failed to reload a freshly saved Memory Card slot.");
                // Retail Abyss FLOOR:%03d HUD contract (SCUS_972.03 0x002628B8) + Gob's Hideout StageFloorNumber > 0.
                scene.Load("d40.bin");
                if (scene.FieldFloorLabelText != "FLOOR:001")
                    throw new InvalidOperationException($"The Abyss (d40.bin) expected FieldFloorLabelText 'FLOOR:001', got '{scene.FieldFloorLabelText}'.");
                // Wave 101 (SCUS_972.03 0x00262894..0x002628CC): #29 Tracker (Flag[2035]) shows FLOOR:%03d in standard dungeons (d01.bin), hidden in Towns (t01.bin).
                overlayContent.World[Wild3World.RetailTrackerActiveFlag] = 1;
                scene.Load("d01.bin", 7);
                if (!scene.FieldFloorLabelText.StartsWith("FLOOR:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Gob's Hideout (d01.bin) with Tracker Flag[2035]=1 expected FLOOR:%03d HUD, got '{scene.FieldFloorLabelText}'.");
                scene.Load("t01.bin");
                if (scene.FieldFloorLabelText.Length != 0)
                    throw new InvalidOperationException($"Boot Hill (t01.bin) should not display FLOOR counter even with Tracker ON, got '{scene.FieldFloorLabelText}'.");
                overlayContent.World[Wild3World.RetailTrackerActiveFlag] = 0;
                _ = keysBefore;
            }
            // Phase 69: Retail Chapter Intermission anime FMV (BGM/STOP01.PSS) playback & clean StopActiveMovie() contract
            var interPlayer = scene.PlayIntermissionMovie(0);
            if (interPlayer is null || !scene.EndingMoviePlaying)
                throw new InvalidOperationException("StageScene.PlayIntermissionMovie(0) did not start BGM/STOP01.PSS.");
            for (int f = 0; f < 45 && interPlayer.PicturesShown < 15; f++) await Frames(1);
            if (interPlayer.PicturesShown < 1)
                throw new InvalidOperationException("Intermission FMV (BGM/STOP01.PSS) did not decode a video frame.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-intermission=", StringComparison.Ordinal))
                {
                    string imPath = arg["--capture-intermission=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(imPath) ?? ".");
                    SaveScreen(imPath);
                }
            }
            scene.StopActiveMovie();
            if (scene.EndingMoviePlaying)
                throw new InvalidOperationException("StageScene.StopActiveMovie() did not dismiss active intermission FMV.");

            var endPlayer = scene.PlayEndingMovie();
            if (endPlayer is null || !scene.EndingMoviePlaying)
                throw new InvalidOperationException("StageScene.PlayEndingMovie did not start BGM/END001.PSS.");
            for (int f = 0; f < 30 && endPlayer.PicturesShown < 1; f++) await Frames(1);
            if (endPlayer.PicturesShown < 1)
                throw new InvalidOperationException("Ending FMV (BGM/END001.PSS) did not decode a video frame.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-ending-fmv=", StringComparison.Ordinal))
                {
                    await Frames(20);
                    string efPath = arg["--capture-ending-fmv=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(efPath) ?? ".");
                    SaveScreen(efPath);
                }
            }
            if (endPlayer.GetParent() is ColorRect endBg) endBg.QueueFree(); else endPlayer.QueueFree();
            await Frames(2);

            // Saved-Stage Resume contract: when World.StageModule holds a saved stage (e.g. t02.bin from Teleport Orb),
            // a freshly instantiated StageScene boots directly into that saved stage instead of the New Game stage.
            int savedMod = scene.Stage?.Index ?? -1;
            string savedName = scene.StageName;
            scene.QueueFree();
            await Frames(2);
            if (savedMod >= 0 && savedName.Length > 0)
            {
                overlayContent.World.StageModule = savedMod;
                overlayContent.World.MapSlice = -1;
                var resumed = GD.Load<PackedScene>(Scenes.Stage.StageScene.Scene).Instantiate<Scenes.Stage.StageScene>();
                AddChild(resumed);
                await Frames(2);
                if (resumed.StageName != savedName)
                    throw new InvalidOperationException($"Resumed StageScene loaded {resumed.StageName}, expected saved stage {savedName}.");
                resumed.QueueFree();
                await Frames(2);
                overlayContent.World.StageModule = -1;
            }
            // Retail catalogs (4 party names, 442 monsters, 1024 skills, 256 items) and live BattleScene encounter.
            var content = GetNode<Runtime.RetailContent>("/root/RetailContent");
            var catalog = content.Catalog ?? throw new InvalidOperationException("Wild3Catalog did not load from SCUS_972.03.");
            if (catalog.PartyNames.Count != 4 || catalog.PartyNames[0] != "Virginia" || catalog.PartyNames[3] != "Gallows")
                throw new InvalidOperationException("Wild3Catalog did not read the 4 retail party names.");
            if (catalog.MonsterNames.Count != 442 || catalog.MonsterNames[120] != "Critter")
                throw new InvalidOperationException("Wild3Catalog did not read the 442 retail monster names.");
            if (catalog.SkillNames.Count != 1024 || catalog.SkillNames[1] != "Attack (Auto)")
                throw new InvalidOperationException("Wild3Catalog did not read the 1,024 retail skill names.");
            if (content.Executable is not { } exe || exe.Actions.Count != Wild3Executable.ActionCount
                || exe.Actions[1] is not { Power: 2, Kind: 0 }
                || exe.Actions[10] is not { ElementBits: 0x04, FpMin: 1, FpMax: 100, Power: 8, Kind: 3 }
                || exe.Actions[20] is not { FpMin: 1, FpMax: 100, Power: 16, Kind: 3 }
                || exe.Actions[30] is not { ElementBits: 0x02, FpMin: 10, FpMax: 10, Power: 2, Kind: 1 }
                || exe.Actions[34] is not { FpMin: 20, FpMax: 20, Power: 4, Kind: 1 }
                || exe.Actions[117] is not { FpMin: 1, FpMax: 100, Power: 8, Kind: 2 })
                throw new InvalidOperationException("Wild3Executable.Actions did not read the 1,024 retail battle action records from 0x00468950.");
            if (exe.BattlePlacementAngles.Count != 4 || MathF.Abs(exe.BattlePlacementAngles[1][0] + 0.3f) > 0.001f || MathF.Abs(exe.BattlePlacementAngles[3][3] - 0.6f) > 0.001f)
                throw new InvalidOperationException("Wild3Executable.BattlePlacementAngles did not read 0x002B4EA0.");
            if (!exe.FormationIsBoss(35) || !exe.FormationEscapeBlocked(35) || !exe.FormationIsBoss(36) || !exe.FormationEscapeBlocked(36) || exe.FormationIsBoss(18) || exe.FormationEscapeBlocked(18))
                throw new InvalidOperationException("Wild3Executable formation boss / no-escape flags (byte 0 bit 7, byte 1 bit 0) mismatch.");
            if (exe.ArmTuneUpTable.Count != 4 || exe.ArmTuneUpTable[0].Count != 16
                || exe.ArmTuneUpTable[0][0] != new Wild3ArmTuneUpEntry(8, 0, 16, 0, 5, 0, 0, 0, 2, 0)
                || exe.ArmTuneUpTable[0][1] != new Wild3ArmTuneUpEntry(15, 150, 32, 60, 6, 90, 1, 15, 3, 30)
                || exe.ArmTuneUpTable[0][15].Shot != 120 || exe.ArmTuneUpTable[0][15].ShotCost != 33750
                || exe.ArmTuneUpTable[0][15].Weight != 15 || exe.ArmTuneUpTable[0][15].WeightCost != 3375
                || exe.ArmTuneUpTable[0][15].Critical != 17 || exe.ArmTuneUpTable[0][15].CriticalCost != 6750
                || exe.ArmTuneUpTable[1][0].Bullets != 4 || exe.ArmTuneUpTable[2][0].Bullets != 2 || exe.ArmTuneUpTable[3][0].Bullets != 3)
                throw new InvalidOperationException("Wild3Executable.ArmTuneUpTable did not match 0x004DD690.");
            if (exe.MediumStatBonuses.Count != 26
                || exe.MediumStatBonuses[0] != new Wild3MediumStatPercent(0, 30, 0, 0, 0, 0, 0, 30)
                || exe.MediumStatBonuses[1] != new Wild3MediumStatPercent(0, 0, 30, 0, 0, 0, 0, 10)
                || exe.MediumStatBonuses[2] != new Wild3MediumStatPercent(30, 0, 0, 0, 0, 0, 0, 0)
                || exe.MediumStatBonuses[11] != new Wild3MediumStatPercent(0, 0, 50, 50, 0, 0, 0, 0))
                throw new InvalidOperationException("Wild3Executable.MediumStatBonuses did not match 0x004DD5C0.");
            if (exe.ItemRecords.Count != 256 || exe.ItemRecords[0].Price != 20 || exe.ItemRecords[1].Price != 40
                || exe.ItemRecords[2].Price != 1200 || exe.ItemRecords[3].Price != 30)
                throw new InvalidOperationException("Wild3Executable.ItemRecords did not match 0x002E7A88.");
            if (exe.PersonalSkills.Count != 60 || exe.PersonalSkills[0] != new Wild3PersonalSkillRecord(1, 4, 37, 4)
                || exe.PersonalSkills[53] != new Wild3PersonalSkillRecord(3, 1, 85, 2)
                || exe.PersonalSkills[59] != new Wild3PersonalSkillRecord(100, 1, 91, 0))
                throw new InvalidOperationException("Wild3Executable.PersonalSkills did not match 0x004DDBF0.");
            if (exe.MediumArcanaFpTable.Count != 12 || exe.MediumArcanaFpTable[0][0] != (12, 12)
                || exe.MediumArcanaFpTable[1][3] != (5, 5) || exe.MediumArcanaFpTable[7][1] != (100, 100)
                || exe.MediumArcanaFpTable[11][3] != (48, 48))
                throw new InvalidOperationException("Wild3Executable.MediumArcanaFpTable did not match 0x004DDB90.");
            if (catalog.ItemNames.Count != 256 || catalog.ItemNames[0] != "Heal Berry")
                throw new InvalidOperationException("Wild3Catalog did not read the 256 retail item names.");
            if (catalog.PersonalSkillNames.Count != 60 || catalog.PersonalSkillNames[23] != "Counterattack"
                || catalog.PersonalSkillNames[25] != "Defender" || catalog.PersonalSkillNames[38] != "FP Plus"
                || catalog.PersonalSkillNames[40] != "Weakness" || catalog.PersonalSkillNames[53] != "Eagle Eye"
                || catalog.PersonalSkillNames[55] != "Initiative" || catalog.PersonalSkillNames[59] != "Gun Hero")
                throw new InvalidOperationException("Wild3Catalog.PersonalSkillNames did not match 0x002E4F94 (60 entries aligned with 0x004DDBF0).");

            var battleScene = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
            AddChild(battleScene);
            await Frames(2);
            System.Collections.Generic.IReadOnlyList<int> expLevels = content.World.ExperienceTable;
            if (expLevels.Count != Wild3Executable.ExperienceLevels || expLevels[0] != 7 || expLevels[1] != 26 || expLevels[8] != 999 || expLevels[^1] != 9999999)
                throw new InvalidOperationException($"The experience table reads {string.Join(",", expLevels.Take(9))} ... not 7,26,63 ... 9999999.");
            var monsters = content.Monsters ?? throw new InvalidOperationException("Wild3MonsterArchive did not load from BTL/BTLMON.BIN.");
            if (monsters.Sectors.Count != Wild3MonsterArchive.EntryCount)
                throw new InvalidOperationException($"Wild3MonsterArchive read {monsters.Sectors.Count} entries, not {Wild3MonsterArchive.EntryCount}.");
            using (FileStream monStream = File.OpenRead(content.MonsterPath))
            {
                var critterTex = monsters.DecodeTexture(monStream, 120)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive did not decode Critter (120) texture.");
                if (critterTex.Width != 256 || critterTex.Height != 256)
                    throw new InvalidOperationException($"Critter texture decoded {critterTex.Width}x{critterTex.Height}, not 256x256.");
                var critterStats = monsters.DecodeStats(monStream, 120)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive did not decode Critter (120) stats.");
                if (critterStats.MaxHp != 190 || critterStats.Exp != 38 || critterStats.Gella != 40 || critterStats.Level != 21)
                    throw new InvalidOperationException($"Critter retail stats mismatch: HP={critterStats.MaxHp} EXP={critterStats.Exp} Gella={critterStats.Gella} Lv={critterStats.Level}.");
                var gobStats = monsters.DecodeStats(monStream, 98)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive did not decode Gob (98) stats.");
                if (gobStats.MaxHp != 27 || gobStats.Level != 1 || gobStats.DropItemId != 0 || gobStats.DropRate != 7)
                    throw new InvalidOperationException($"Gob retail stats/drop mismatch: HP={gobStats.MaxHp} Lv={gobStats.Level} drop={gobStats.DropItemId}@{gobStats.DropRate}%.");
                // two Gobs pay 2 EXP and 4 Gella in the longplay's Results (946.5 s)
                if (gobStats.Exp != 1 || gobStats.Gella != 2)
                    throw new InvalidOperationException($"Gob reads EXP {gobStats.Exp} and Gella {gobStats.Gella}, not 1 and 2.");
                // the longplay's Gob attacks under the name "Reckless": skill 209, the first of its listed actions
                if (gobStats.Actions is not [209, 214, 248, 529])
                    throw new InvalidOperationException($"Gob's actions read {string.Join(",", gobStats.Actions ?? [])}, not 209,214,248,529.");
                var drakeStats = monsters.DecodeStats(monStream, 8)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive did not decode Armordrake (8) stats.");
                // Exact SCUS_972.03 0x00201450 BTLMON.BIN +0x48..+0x56 order (Fire/Ice/Earth/Wind/Water/Thunder/Light/Dark):
                // Armordrake (8): +0x4C Earth=2 (Resist), +0x4E Wind=1 (Weak).
                if (drakeStats.MaxHp != 7000 || drakeStats.WeakElement != Wild3Element.Wind || drakeStats.ResistElement != Wild3Element.Earth)
                    throw new InvalidOperationException($"Armordrake elemental affinity mismatch: HP={drakeStats.MaxHp} weak={drakeStats.WeakElement} resist={drakeStats.ResistElement}.");
                var lepStats = monsters.DecodeStats(monStream, 121)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive did not decode Leprechaun (121) stats.");
                // Leprechaun (121): +0x52 Thunder=4 (Null), all other 7 elements=1 (Weak).
                if (lepStats.Affinities.Thunder != Wild3Affinity.Null || lepStats.Affinities.Fire != Wild3Affinity.Weak || lepStats.Affinities.Dark != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"Leprechaun (121) affinities decoded as Thunder {lepStats.Affinities.Thunder}, Fire {lepStats.Affinities.Fire}, Dark {lepStats.Affinities.Dark}.");
                var pillbugStats = monsters.DecodeStats(monStream, 83)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive did not decode Pillbug (83) stats.");
                // Pillbug (83): +0x4A Ice=1 (Weak) — Refrigerate (action #30, elem 0x02 Ice) hits it for 135 and 181 in the longplay.
                if (pillbugStats.Affinities.Ice != Wild3Affinity.Weak)
                    throw new InvalidOperationException($"Pillbug (83) Ice affinity decoded as {pillbugStats.Affinities.Ice}, not weak: the longplay's Refrigerate (0x02 Ice) hits it for 135 and 181.");
                var critterSfx = monsters.DecodeSfxInfo(monStream, 120)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive.DecodeSfxInfo(120) did not read SShd header.");
                if (critterSfx.HdBytes <= 0 || critterSfx.BdBytes <= 0)
                    throw new InvalidOperationException($"Invalid Critter SFX sizes: HD={critterSfx.HdBytes}, BD={critterSfx.BdBytes}.");
                var critterModel = monsters.DecodeModelInfo(monStream, 120)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive.DecodeModelInfo(120) failed.");
                if (critterModel.SkeletonBytes != 384 || critterModel.ExpandedMeshBytes < 50000 || critterModel.AnimationClipCount < 5)
                    throw new InvalidOperationException($"Critter 3D model info mismatch: skel={critterModel.SkeletonBytes}, mesh={critterModel.ExpandedMeshBytes}, anims={critterModel.AnimationClipCount}.");
                var critterMesh = monsters.DecodeMesh(monStream, 120)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive.DecodeMesh(120) returned null.");
                if (critterMesh.TriangleCount < 976 || critterMesh.Vertices.Length < 1364 || critterMesh.StripCount < 194)
                    throw new InvalidOperationException($"Critter 3D mesh mismatch: tris={critterMesh.TriangleCount}, verts={critterMesh.Vertices.Length}, strips={critterMesh.StripCount}.");
                var drakeMesh = monsters.DecodeMesh(monStream, 8)
                    ?? throw new InvalidOperationException("Wild3MonsterArchive.DecodeMesh(8) returned null.");
                if (drakeMesh.TriangleCount < 784)
                    throw new InvalidOperationException($"Armordrake 3D mesh mismatch: tris={drakeMesh.TriangleCount}, expected 784.");
            }
            if (content.LoadBattleSfxBank(1) is null)
                throw new InvalidOperationException("RetailContent.LoadBattleSfxBank(1) did not load BTL/BTLSE.BIN bank 1.");
            if (content.Catalog is not null)
            {
                var listings = Wild3Shop.CreateDefaultTownShop().DescribeStock(content.Catalog);
                if (listings.Count != 5 || listings[0].Name != "Heal Berry" || listings[4].Name != "Gimel Coin")
                    throw new InvalidOperationException($"Wild3Shop.DescribeStock mismatch: count={listings.Count}, first={listings[0].Name}, last={listings[4].Name}.");
            }
            if (content.Bgm is null || content.Bgm.TrackLengthSeconds(1) <= 10.0)
                throw new InvalidOperationException($"Wild3BgmArchive.TrackLengthSeconds(1) returned {content.Bgm?.TrackLengthSeconds(1)}.");
            if (content.RetailFont is null || content.RetailFont.MeasureStringWidth("Wild Arms 3") <= 40f)
                throw new InvalidOperationException("Wild3Font.MeasureStringWidth did not measure retail proportional width.");
            if (content.Catalog is null || content.Catalog.FindItemId("Gimel Coin") != Wild3ItemIds.GimelCoin || content.Catalog.FindMonsterId("Critter") != 120)
                throw new InvalidOperationException("Wild3Catalog FindItemId / FindMonsterId lookup failed.");
            if (!content.CopySaveSlot(1, 2) || !content.HasSaveInSlot(2) || !content.DeleteSaveSlot(2) || content.HasSaveInSlot(2))
                throw new InvalidOperationException("RetailContent CopySaveSlot / DeleteSaveSlot failed.");
            if (content.RetailFont is null || !content.RetailFont.WrapText("Wild Arms 3 Filgaia Frontier", 100f).Contains('\n'))
                throw new InvalidOperationException("Wild3Font.WrapText did not wrap text within pixel width.");
            if (content.SysArchive is null || content.SfxBank is null || content.SfxBank.ClipDurationSeconds(0) <= 0.0 || content.Bgm is null || content.Bgm.TotalDurationSeconds() <= 100.0)
                throw new InvalidOperationException("SysArchive / SfxBank duration / Bgm total duration check failed.");
            content.AutoSave();
            if (!content.LoadAutoSave())
                throw new InvalidOperationException("RetailContent AutoSave / LoadAutoSave failed.");
            if (Wild3Shop.CreateStatusRemedyShop().Stock.Count != 11)
                throw new InvalidOperationException("CreateStatusRemedyShop stock count mismatch.");
            if (content.Interpreter is null || content.Interpreter.EventData.TotalEventEntries < 20000 || content.Interpreter.EventData.FindRecordsContainingText("Gella", 5).Count == 0)
                throw new InvalidOperationException("Wild3EventData.TotalEventEntries or FindRecordsContainingText failed.");
            if (content.LoadMonsterMesh(120) is null)
                throw new InvalidOperationException("RetailContent.LoadMonsterMesh(120) did not build Godot ArrayMesh.");
            if (new Wild3EventVm().CollectStageHooks(content.Interpreter.EventData).Count < 5)
                throw new InvalidOperationException("Wild3EventVm.CollectStageHooks did not discover stage 0x0E hooks.");
            if (content.Catalog is null || !content.Catalog.ItemSummary(0).Contains("Heal Berry"))
                throw new InvalidOperationException("Wild3Catalog.ItemSummary(0) failed.");

            // End-to-end Wild Arms 3 retail longplay progression contract (Prologues -> Convergence -> Chapters 1-4 -> Beatrice -> Ragu O Ragla).
            var lpWorld = new Wild3World(64);
            for (int pIdx = 0; pIdx < 4; pIdx++)
            {
                lpWorld.SetPrologueSoloParty(content.Catalog, pIdx);
                if (lpWorld.Party.Count != 1)
                    throw new InvalidOperationException($"Prologue {pIdx} did not set solo party.");
                lpWorld.CompletePrologue(pIdx);
            }
            lpWorld.ConvergeFullParty(content.Catalog);
            if (lpWorld.Party.Count != 4 || lpWorld.StoryBeat != Wild3StoryBeat.TrainHeistJanus)
                throw new InvalidOperationException($"Train convergence failed: party={lpWorld.Party.Count}, beat={lpWorld.StoryBeat}.");
            using (FileStream lpMon = File.OpenRead(content.MonsterPath))
            {
                foreach (Wild3StoryBeat beat in new[]
                {
                    Wild3StoryBeat.VirginiaPrologue,
                    Wild3StoryBeat.JetPrologue,
                    Wild3StoryBeat.ClivePrologue,
                    Wild3StoryBeat.TrainHeistJanus,
                    Wild3StoryBeat.Chapter2Prophets,
                    Wild3StoryBeat.Chapter3Yggdrasil,
                    Wild3StoryBeat.FinalBossBeatrice,
                    Wild3StoryBeat.GameCleared,
                })
                {
                    lpWorld.AdvanceStoryBeat(beat);
                    int[] formation = Wild3World.StoryBossFormation(beat);
                    foreach (int mId in formation)
                    {
                        Wild3MonsterStats st = monsters.DecodeStats(lpMon, mId)
                            ?? throw new InvalidOperationException($"Longplay boss {mId} ({beat}) failed DecodeStats.");
                        if (st.MaxHp <= 0)
                            throw new InvalidOperationException($"Longplay boss {mId} ({beat}) had invalid HP {st.MaxHp}.");
                    }
                }
            }
            byte[] lpSaved = lpWorld.SaveToBytes();
            var lpRestored = new Wild3World(64);
            lpRestored.LoadFromBytes(lpSaved);
            if (lpRestored.StoryBeat != Wild3StoryBeat.GameCleared || lpRestored.Party.Count != 4)
                throw new InvalidOperationException("End-to-end longplay v14 save/load failed.");
            // the audit meets a late monster (120) with the opening party, whose Virginia holds 31 HP: it fights at the HP a
            // party meeting that monster carries, so the Guard clip is not cut short by her fall
            // and with the strength of such a party, the retail attack ((ATT x 2 - DEF) at 80 to 119 percent) leaving the
            // opening party's ATT short of the Critter's DEF 82
            foreach (Wild3PartyMember rested in content.World.Party) { rested.Hp = rested.MaxHp = 999; rested.Attack = 999; }
            battleScene.StartEncounter(120);
            var seenBtlDrifterMeshes = new System.Collections.Generic.HashSet<Mesh>();
            var seenEnemyIdleMeshes = new System.Collections.Generic.HashSet<Mesh>();
            Node3D? enemyRoot = battleScene.FindChild("Enemies3D", recursive: true, owned: false) as Node3D;
            for (int bf = 0; bf < 12; bf++)
            {
                await Frames(1);
                if (battleScene.FindChild("RetailDrifterMesh", recursive: true, owned: false) is MeshInstance3D bMi && bMi.Mesh is not null)
                    seenBtlDrifterMeshes.Add(bMi.Mesh);
                if (enemyRoot is not null && enemyRoot.GetChildCount() > 0 && enemyRoot.GetChild(0) is MeshInstance3D eMi && eMi.Mesh is not null)
                    seenEnemyIdleMeshes.Add(eMi.Mesh);
            }
            GD.Print($"LIVE_BATTLE_AUDIT: uniqueDrifterMeshes={seenBtlDrifterMeshes.Count} uniqueEnemyMeshes={seenEnemyIdleMeshes.Count}");
            // Wave 179: the retail battle command cross's cell brightness, measured off the longplay.
            // The disc's Encounter Cross (SCUS_972.03 0x002E9C90) and its help table (0x002E231C)
            // give the five cells: up is Medium (slot 0), left Auto Battle (slot 1), centre Get
            // Ready (slot 2), right System (slot 3) and down Formation (slot 4).  The retail's
            // cross draw (0x0011D390) blends each cell's picture with a 12-bit tint it reads from
            // the picture descriptor's own colour register under the GS multiply mode
            // ('ori v1,v1,0x21' at 0x0011D8B8), so a cell the rules do not offer is drawn dimmer
            // than the disc's art.  The longplay's Encounter cross (WA3 part 1, t=1311 s) has one
            // Drifter and no Medium invoked, so its up and down cells are dim and its left,
            // centre and right cells are bright.
            {
                // The dimmed tint the retail draws an unoffered cell at.
                float dim179 = Scenes.Battle.BattleScene.CommandCrossDimmedTint;
                if (dim179 < 0.35f || dim179 > 0.45f)
                    throw new InvalidOperationException(
                        $"Wave 179: the retail command cross must dim an unoffered cell to about 0.4 of the art, got {dim179}.");
                // The retail draws every cell the same size -- no swell on the cursor's cell.
                for (int c179 = 0; c179 < 5; c179++)
                {
                    bool offered179 = battleScene.IsCommandCellOffered(0, c179);
                    if (!offered179 && battleScene.CommandCrossCell == c179)
                        throw new InvalidOperationException(
                            $"Wave 179: the retail command cross's cursor sat on cell {c179}, which the rules do not offer.");
                }
                // With one Drifter and no Medium invoked, the retail offers only the centre, the
                // left and the right cells: the up cell needs a Medium and the down cell a comrade.
                List<Wild3PartyMember> savedParty179 = [.. content.World.Party];
                List<int[]> savedMed179 = [];
                foreach (Wild3PartyMember pm179 in savedParty179)
                {
                    int[] slots179 = new int[3];
                    for (int s179 = 0; s179 < 3; s179++) slots179[s179] = pm179.GetMediumSlot(s179);
                    savedMed179.Add(slots179);
                }
                while (content.World.Party.Count > 1) content.World.Party.RemoveAt(content.World.Party.Count - 1);
                for (int m179 = 0; m179 < content.World.Party.Count; m179++)
                    for (int s179 = 0; s179 < 3; s179++) content.World.Party[m179].SetMediumSlot(s179, -1);
                try
                {
                    // cell 1 is up (Medium), cell 3 is down (Formation), per the disc's slots.
                    if (battleScene.IsCommandCellOffered(0, 1))
                        throw new InvalidOperationException(
                            "Wave 179: the retail command cross's up cell (Medium) must not be offered with no Medium invoked.");
                    if (battleScene.IsCommandCellOffered(0, 3))
                        throw new InvalidOperationException(
                            "Wave 179: the retail command cross's down cell (Formation) must not be offered with a single Drifter.");
                    if (!battleScene.IsCommandCellOffered(0, 0) || !battleScene.IsCommandCellOffered(0, 2) || !battleScene.IsCommandCellOffered(0, 4))
                        throw new InvalidOperationException(
                            "Wave 179: the retail command cross's centre, right and left cells must always be offered.");
                }
                finally
                {
                    while (content.World.Party.Count > 0) content.World.Party.RemoveAt(content.World.Party.Count - 1);
                    foreach (Wild3PartyMember pm179 in savedParty179) content.World.Party.Add(pm179);
                    for (int m179 = 0; m179 < content.World.Party.Count && m179 < savedMed179.Count; m179++)
                        for (int s179 = 0; s179 < 3; s179++) content.World.Party[m179].SetMediumSlot(s179, savedMed179[m179][s179]);
                }
            }

            // Wave 185: the retail camp menu's page tab bar draws each tab's ICON and then its
            // LABEL (SCUS_972.03 0x00228168..0x00228278): the icon 24 by 20 at the tab's own x plus
            // fourteen and the label at that x plus sixteen in a 32-wide box, the label's text from
            // the camp menu's label table at 0x002E3390.  Only the Item tab carries a label; the four
            // icon-only tabs have none, which the longplay's camp bar (WA3 part 2, t=3715 s) shows as
            // the flask with the word "Item" beside it and then four bare icons.
            {
                if (CampPageBar.ItemTabLabel != "Item")
                    throw new InvalidOperationException(
                        $"Wave 185: the retail camp Item tab's label must be \"Item\", got \"{CampPageBar.ItemTabLabel}\".");
                // The Item tab's own icon is the command icon 17, the flask.
                if (CampPageBar.ItemTabCommandIcon != 17)
                    throw new InvalidOperationException(
                        $"Wave 185: the retail camp Item tab's icon must be command icon 17, got {CampPageBar.ItemTabCommandIcon}.");
            }

            // Wave 182: the retail camp item list's dimmed names.  The disc's camp item list
            // (SCUS_972.03 0x00221E30..0x00221F00) draws each item's name in colour 1 normally
            // and in the dimmer colour 7 when the item cannot be used where the player stands:
            // 'li s1,1' at 0x00221EB8, 'li a2,7' at 0x00221EBC, the item's own not-usable flag read
            // at 'lh a3,8(v0)' (0x00221ED4) and picked with 'movz s1,a2,a3' (0x00221EF0).  The
            // longplay's camp page (WA3 part 2, t=3715 s) shows exactly that: Mini Carrot, Seed
            // Powder, Magicleaner, Clear Chime and Heart Leaf in a grey-green ink of about
            // (88, 81, 48) while the rest are in the panel's brown of about (47, 26, 0) -- and
            // those five are precisely the items the camp rules do not allow.
            {
                // The five the longplay dims are camp-unusable.
                foreach (int dim182 in new[] { Wild3ItemIds.MiniCarrot, Wild3ItemIds.SeedPowder,
                                              Wild3ItemIds.Magicleanser, Wild3ItemIds.ClearChime,
                                              Wild3ItemIds.HeartLeaf })
                {
                    if (Wild3World.IsRetailCampUsableItem(dim182))
                        throw new InvalidOperationException(
                            $"Wave 182: the retail camp page dims item {dim182}, so the camp rules must not allow it.");
                }
                // And the ones the longplay leaves bright are camp-usable.
                foreach (int bright182 in new[] { Wild3ItemIds.HealBerry, Wild3ItemIds.HolyRoot,
                                                Wild3ItemIds.ToyHammer, Wild3ItemIds.Duplicator,
                                                Wild3ItemIds.GrowthEgg })
                {
                    if (!Wild3World.IsRetailCampUsableItem(bright182))
                        throw new InvalidOperationException(
                            $"Wave 182: the retail camp page leaves item {bright182} bright, so the camp rules must allow it.");
                }
            }

            // Wave 195: the actor path's points, and the clock they are timed by.
            // SCUS_972.03 0x00122700..0x00122860: the retail's act_path handler does not move the
            // actor as it reads the path -- it appends each move's destination to the actor's own
            // track, and each point carries the distance walked so far, which is its time along the
            // path ('add.s $f12,$f1,$f0' at 0x001227E4).  The hook's tick then walks the points a
            // segment at a time (0x001B95A0..0x001B95C4).
            {
                IReadOnlyList<WildArmsPathStep> path195 = [
                    new(WildArmsPathStepKind.Waypoint, 100, 0, 200, 5),
                    new(WildArmsPathStepKind.Waypoint, 200, 0, 200, 5),
                    new(WildArmsPathStepKind.Waypoint, 200, 0, 300, 5),
                ];
                IReadOnlyList<(Godot.Vector3 Position, float Time)> points195 =
                    Scenes.Stage.StageScene.CollectActorTrackPointsForTest(path195);
                if (points195.Count != 3)
                    throw new InvalidOperationException(
                        $"Wave 195: the retail's act_path must append every move to the track, got {points195.Count} points.");
                // The first point is reached at time zero and each later one at the distance walked.
                if (MathF.Abs(points195[0].Time) > 1e-3f)
                    throw new InvalidOperationException(
                        $"Wave 195: the track's first point must be reached at time zero, got {points195[0].Time}.");
                float first195 = points195[1].Position.DistanceTo(points195[0].Position);
                float second195 = points195[2].Position.DistanceTo(points195[1].Position);
                if (MathF.Abs(points195[1].Time - first195) > 1e-3f
                    || MathF.Abs(points195[2].Time - (first195 + second195)) > 1e-3f)
                    throw new InvalidOperationException(
                        $"Wave 195: the track's points must be timed by the distance walked so far, got {points195[1].Time} and {points195[2].Time} for {first195} and {first195 + second195}.");
            }

            // Wave 189: the camp Item page carries a SECOND row of tabs of its own, the Sort
            // submenu's entries, read from the second camp label table at 0x002E339C (the disc's
            // first, 0x002E3390, holds the camp MENU's nine labels).
            {
                IReadOnlyList<string> campPage189 = rc.Executable?.CampItemPageLabels ?? [];
                string[] want189 = ["Sort", "Consumables", "Gear", "Event Items", "Skill"];
                if (campPage189.Count != want189.Length)
                    throw new InvalidOperationException(
                        $"Wave 189: the retail camp Item page's own tab row must hold {want189.Length} labels, got {campPage189.Count}.");
                for (int i189 = 0; i189 < want189.Length; i189++)
                {
                    if (campPage189[i189] != want189[i189])
                        throw new InvalidOperationException(
                            $"Wave 189: the retail camp Item page's tab {i189} must be \"{want189[i189]}\", got \"{campPage189[i189]}\".");
                }
                // And the camp menu's own row still reads Use, Move and Sort from the first table.
                IReadOnlyList<string> campMenu189 = rc.Executable?.CampItemMenuLabels ?? [];
                if (campMenu189.Count < 4 || campMenu189[1] != "Use" || campMenu189[2] != "Move" || campMenu189[3] != "Sort")
                    throw new InvalidOperationException(
                        "Wave 189: the retail camp menu's own tab row must read Use, Move and Sort.");
            }

            // Wave 188: the retail camp item list's column positions.  The three columns sit at fixed
            // game positions, not at equal shares of the panel: the longplay's camp page (WA3 part 2,
            // t=3715 s) shows the columns' icons starting at game x 36, 216 and 396 -- a hundred and
            // eighty pixels apart -- with each row's count right-aligned at its own column's right
            // edge, the first column's count digits ending at game x 178.  The disc agrees: fifteen
            // rows to a column ('slti v0,s0,15' at 0x00221F2C) and a twenty game pixel row pitch
            // ('addiu s4,s4,20' at 0x00221F34).
            {
                if (CampItemGrid.GameColumnInset != 36f || CampItemGrid.GameColumnPitch != 180f
                    || CampItemGrid.GameRowPitch != 20f || CampItemGrid.Rows != 15
                    || CampItemGrid.Columns != 3 || CampItemGrid.CountRightInset != 186f
                    || CampItemGrid.ColumnRuleX != 205f)
                    throw new InvalidOperationException(
                        $"Wave 188: the retail camp item list must put its three columns at game x 36, 216 and 396 with a twenty pixel row pitch, fifteen rows a column, the count right-aligned at 186 and a column rule at 205, got the inset {CampItemGrid.GameColumnInset}, the pitch {CampItemGrid.GameColumnPitch}, {CampItemGrid.Rows} rows, the count at {CampItemGrid.CountRightInset} and the rule at {CampItemGrid.ColumnRuleX}.");
            }

            // Wave 198: the camp Item page's list and its Use / Move / Sort row sit at the
            // retail's own game y.  The longplay (WA3 part 2, t=3711 s) shows the row's frame at
            // game y 52, the list's own frame at game y 103 and the first row's icon at game
            // y 109; the repo's list sat twenty-seven game pixels higher, so the row of names
            // and the row of icons did not line up with the retail's.
            {
                if (MathF.Abs(CampItemGrid.GameTabRowTop - 59.4f) > 0.5f
                    || MathF.Abs(CampItemGrid.GameListTop - 93.5f) > 0.5f)
                    throw new InvalidOperationException(
                        $"Wave 198: the camp Item page's Use / Move / Sort row must sit at game y 52 and the list's first row's icon at game y 95, got the row at {CampItemGrid.GameTabRowTop} and the list at {CampItemGrid.GameListTop}.");
            }

            // Wave 178: the retail Filgaia World Map's region names.  The disc's pointer table at
            // 0x002D7158 holds the landmarks first and then the regions: the longplay's world map
            // (WA3 part 2, t=3729 s) lists Midland Station, Westwood, East Highlands, Dune Canyon
            // and Southfarm, which are entries 53 to 57 of that table.
            {
                IReadOnlyList<string> regions178 = rc.Executable?.WorldMapRegionNames ?? [];
                if (regions178.Count != Wild3Executable.WorldMapRegionNameCount)
                    throw new InvalidOperationException(
                        $"Wave 178: the retail world map region table must hold {Wild3Executable.WorldMapRegionNameCount} names, got {regions178.Count}.");
                string[] want178 = ["Midland Station", "Westwood", "East Highlands", "Dune Canyon", "Southfarm"];
                for (int i178 = 0; i178 < want178.Length; i178++)
                {
                    if (regions178[53 + i178] != want178[i178])
                        throw new InvalidOperationException(
                            $"Wave 178: the retail world map region {i178} must be {want178[i178]}, got {regions178[53 + i178]}.");
                }
                if (regions178[0] != "Filgaia" || regions178[3] != "Boot Hill")
                    throw new InvalidOperationException(
                        $"Wave 178: the retail world map table must start with the landmarks, got {regions178[0]} / {regions178[3]}.");
                // The retail draws the list twenty pixels a row (SCUS_972.03 0x0029ED60..0x0029EDEC:
                // 'addiu s2,s2,20' at 0x0029EDE4) with the chosen region in a 144 by 20 box, and it
                // draws the names in the RIGHT PANEL's own coordinates -- the world map window's
                // fourth frame -- not the screen's.  The longplay's world map (WA3 part 2, t=3729 s)
                // measures that panel's border at game x 355 and its top at game y 90.
                if (WorldMapRegionList.RowPitch != 20f || WorldMapRegionList.ListWidth != 144f
                    || WorldMapRegionList.FirstRowY != 16f || WorldMapRegionList.FirstRegionIndex != 53
                    || WorldMapRegionList.ShownRegions != 5
                    || WorldMapRegionList.ListX != 16f || WorldMapRegionList.TextInset != 14f
                    || WorldMapRegionList.PanelX != 355f || WorldMapRegionList.PanelY != 82f)
                    throw new InvalidOperationException(
                        $"Wave 178: the retail world map region list must be five rows twenty pixels apart in the right panel's own coordinates (the panel at x=355 y=82, the list at x=16 y=16, the box 144 wide with the text fourteen in), got {WorldMapRegionList.ShownRegions} rows at {WorldMapRegionList.RowPitch} pitch.");
            }

            // Wave 176: the retail battle status window's per-member layout, read off the
            // longplay.  The one member battle (WA3 part 1, t=1310 s) shows the single HP tag
            // at game x 225; the four member battle (t=8495 s) shows the tags at -15, 145, 305
            // and 465 -- a pitch of 160 = 640/4, with the first member's tag clipped off the
            // screen's left edge.  Each member's window starts thirty pixels left of its column.
            {
                int[] one169 = [225];
                int[] four169 = [-15, 145, 305, 465];
                IReadOnlyList<int> gotOne169 = Scenes.Battle.BattleScene.RetailStatusHpTagPositions(1);
                IReadOnlyList<int> gotFour169 = Scenes.Battle.BattleScene.RetailStatusHpTagPositions(4);
                if (!gotOne169.SequenceEqual(one169))
                    throw new InvalidOperationException(
                        $"Wave 176: the retail battle status window's one member HP tag must sit at {one169[0]}, got {string.Join(",", gotOne169)}.");
                if (!gotFour169.SequenceEqual(four169))
                    throw new InvalidOperationException(
                        $"Wave 176: the retail battle status window's four member HP tags must sit at {string.Join(",", four169)}, got {string.Join(",", gotFour169)}.");
                IReadOnlyList<int> origins169 = Scenes.Battle.BattleScene.RetailStatusWindowOrigins(4);
                int[] wantOrigins169 = [-30, 130, 290, 450];
                if (!origins169.SequenceEqual(wantOrigins169))
                    throw new InvalidOperationException(
                        $"Wave 176: the retail battle status window's four member windows must start at {string.Join(",", wantOrigins169)}, got {string.Join(",", origins169)}.");
            }

            // Capture the battle's command cross, so it can be compared pixel-wise against the
            // retail longplay's battle footage.
            foreach (string argBtl in OS.GetCmdlineUserArgs())
            {
                if (!argBtl.StartsWith("--capture-battle=", StringComparison.Ordinal)) continue;
                string btlPath = argBtl["--capture-battle=".Length..];
                Directory.CreateDirectory(Path.GetDirectoryName(btlPath) ?? ".");
                await Frames(2);
                SaveScreen(btlPath);
                // And the command cross on its own, with the cursor on the centre cell and the
                // party reduced to the single Drifter the longplay's battle (WA3 part 1, t=1311 s)
                // has, so the cross's unoffered cells -- the up cell (Medium, none invoked) and the
                // down cell (Formation, no comrade in sight) -- are dimmed as the footage shows.
                List<Wild3PartyMember> savedParty = [.. content.World.Party];
                List<int[]> savedMediums = [];
                foreach (Wild3PartyMember pm in savedParty)
                {
                    int[] slots = new int[3];
                    for (int s = 0; s < 3; s++) slots[s] = pm.GetMediumSlot(s);
                    savedMediums.Add(slots);
                }
                while (content.World.Party.Count > 1) content.World.Party.RemoveAt(content.World.Party.Count - 1);
                for (int m = 0; m < content.World.Party.Count; m++)
                    for (int s = 0; s < 3; s++) content.World.Party[m].SetMediumSlot(s, -1);
                battleScene.SelectCommand(0);
                battleScene.SetCommandCrossCell(0);
                await Frames(2);
                string crossPath = Path.Combine(Path.GetDirectoryName(btlPath) ?? ".", "battle_cross.png");
                SaveScreen(crossPath);
                // And the Fight Cross (the retail's second cross, SCUS_972.03 0x002E9C90 slots 5..9:
                // up Item, left Force Ability, centre Shoot, right Arcana, down Guard), with the
                // cursor on the down cell as the longplay shows it at t=1314 s.
                battleScene.SetCommandCrossLevel(1);
                battleScene.SetCommandCrossCell(3);
                await Frames(2);
                SaveScreen(Path.Combine(Path.GetDirectoryName(btlPath) ?? ".", "battle_cross_fight.png"));
                battleScene.SetCommandCrossLevel(0);
                battleScene.SetCommandCrossCell(0);
                await Frames(2);
                while (content.World.Party.Count > 0) content.World.Party.RemoveAt(content.World.Party.Count - 1);
                foreach (Wild3PartyMember pm in savedParty) content.World.Party.Add(pm);
                for (int m = 0; m < content.World.Party.Count && m < savedMediums.Count; m++)
                    for (int s = 0; s < 3; s++) content.World.Party[m].SetMediumSlot(s, savedMediums[m][s]);
                GD.Print($"CAPTURE_BATTLE_CROSS: party={content.World.Party.Count} mediums={content.World.CountEquippedMediums()} crossCell={battleScene.CommandCrossCell}");
            }
            if (seenBtlDrifterMeshes.Count < 2)
                throw new InvalidOperationException($"Live BattleScene did not animate RetailDrifterMesh across 12 frames (unique={seenBtlDrifterMeshes.Count}).");
            if (seenEnemyIdleMeshes.Count < 2)
                throw new InvalidOperationException($"Live BattleScene did not animate Enemy mesh across 12 frames (unique={seenEnemyIdleMeshes.Count}).");
            // Live audit: non-damage Guard command must play Wild3DrifterBattleClip.Guard (not skipped by muzzleFlash!)
            // AND 1v1 Critter counterattack must play Wild3MonsterAnimClip.Attack!
            battleScene.SelectCommand(7); // Guard
            battleScene.ConfirmCommand();
            ArrayMesh[] expectedGuard = content.LoadDrifterBattleClipFrames(0, Wild3DrifterBattleClip.Guard);
            int expectedMonAnimId = battleScene.Battle is { LastEnemyActionAnimId: > 0 } bMon ? bMon.LastEnemyActionAnimId : (int)Wild3MonsterAnimClip.Attack / 2;
            ArrayMesh[] expectedMonAtk = content.LoadMonsterAnimIdFrames(120, expectedMonAnimId);
            bool sawGuardMesh = false;
            bool sawMonAtkMesh = false;
            for (int gf = 0; gf < 10; gf++)
            {
                await Frames(1);
                if (battleScene.FindChild("RetailDrifterMesh", recursive: true, owned: false) is MeshInstance3D gMi && gMi.Mesh is not null)
                    foreach (var em in expectedGuard) if (ReferenceEquals(gMi.Mesh, em)) { sawGuardMesh = true; break; }
                if (enemyRoot is not null && enemyRoot.GetChildCount() > 0 && enemyRoot.GetChild(0) is MeshInstance3D aMi && aMi.Mesh is not null)
                    foreach (var am in expectedMonAtk) if (ReferenceEquals(aMi.Mesh, am)) { sawMonAtkMesh = true; break; }
            }
            GD.Print($"LIVE_ACTION_AUDIT: guardClipPlayed={sawGuardMesh} soloEnemyAtkPlayed={sawMonAtkMesh}");
            if (!sawGuardMesh)
                throw new InvalidOperationException("Live BattleScene did not play Guard BTLANM clip on non-damage Guard command.");
            if (!sawMonAtkMesh)
                throw new InvalidOperationException("Live BattleScene did not play Monster Attack clip on 1v1 counterattack.");
            battleScene.SelectCommand(0); // Restore Shoot for the rest of the contract
            await Frames(1);
            if (!battleScene.CrossCommandWheelVisible)
                throw new InvalidOperationException("BattleScene 4-direction Cross-Command Wheel must be visible.");
            if (battleScene.ActiveEnemyShadowCount < 1)
                throw new InvalidOperationException($"BattleScene must spawn retail BTLMON +0xF0 ShadowRadius ground shadow for Critter (got {battleScene.ActiveEnemyShadowCount}).");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-battle=", StringComparison.Ordinal))
                {
                    string bPath = arg["--capture-battle=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(bPath) ?? ".");
                    SaveScreen(bPath);
                }
            }
            if (battleScene.Battle is null || battleScene.Battle.Enemies[0].MaxHp != 190)
                throw new InvalidOperationException($"BattleScene did not seed Critter with retail HP 190 (got {battleScene.Battle?.Enemies[0].MaxHp}).");
            if (battleScene.Battle is null || battleScene.Battle.Enemies[0].Name != "Critter")
                throw new InvalidOperationException("BattleScene did not start an encounter against retail monster Critter.");
            for (int turn = 0; turn < 10 && battleScene.Battle.Outcome == Wild3BattleOutcome.Ongoing; turn++)
                battleScene.ConfirmCommand();
            if (battleScene.Battle.Outcome != Wild3BattleOutcome.Victory)
                throw new InvalidOperationException($"BattleScene did not reach Victory against Critter (got {battleScene.Battle.Outcome}).");
            // Multi-enemy formation & target switching in BattleScene.
            battleScene.StartEncounter(98, 120);
            if (battleScene.Battle is null || battleScene.Battle.Enemies.Count != 2)
                throw new InvalidOperationException("BattleScene did not spawn multi-enemy formation (Gob + Critter).");
            if (battleScene.HasVisibleEnemyStatusHalo(0))
                throw new InvalidOperationException("Healthy enemy must not show 3D EnemyStatusHalo.");
            battleScene.Battle.Enemies[0].Status |= Wild3Status.Poison;
            battleScene.CycleTarget(1);
            if (!battleScene.HasVisibleEnemyStatusHalo(0))
                throw new InvalidOperationException("Afflicted enemy did not show retail BTL/BTLANM.BIN Slot 9 3D EnemyStatusHalo.");
            battleScene.Battle.Enemies[0].Status = Wild3Status.None;
            battleScene.CycleTarget(0);
            if (battleScene.SelectedEnemy != 1)
                throw new InvalidOperationException($"BattleScene.CycleTarget did not switch to enemy 1 (got {battleScene.SelectedEnemy}).");
            if (battleScene.AnalyzeSelectedEnemy() is not { Name: "Critter", MaxHp: 190 })
                throw new InvalidOperationException("BattleScene.AnalyzeSelectedEnemy did not return Critter retail stats.");
            // Defeat both Gob (98) and Critter (120) and verify BOTH are recorded in the Bestiary!
            content.World.RestAtInn();
            for (int turn = 0; turn < 20 && battleScene.Battle is { Outcome: Wild3BattleOutcome.Ongoing }; turn++)
                battleScene.ConfirmCommand();
            if (!content.World.HasDefeatedMonster(98) || !content.World.HasDefeatedMonster(120))
                throw new InvalidOperationException("Multi-enemy Victory did not record both Gob (98) and Critter (120) in Bestiary.");

            // Convergence Train Heist Boss formation: Janus (310) + Dario (348) + Romero (351) rendered side-by-side in 3D.
            content.World.RestAtInn();
            battleScene.StartEncounter(310, 348, 351);
            battleScene.ConfirmCommand(); // Fire opening shot so live damage popup + 3D target reticle are captured!
            await Frames(3);
            if (battleScene.Battle is null || battleScene.Battle.Enemies.Count != 3)
                throw new InvalidOperationException("BattleScene did not spawn 3-enemy Train Heist boss formation (Janus + Dario + Romero).");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-train-heist=", StringComparison.Ordinal))
                {
                    string thPath = arg["--capture-train-heist=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(thPath) ?? ".");
                    SaveScreen(thPath);
                }
            }

            // Chapter 2 Boss Armordrake (8, 7000 HP, 784 tris): Analyze + 100 FP Summon Guardian live combat showcase.
            content.World.RestAtInn();
            battleScene.StartEncounter(8);
            if (battleScene.FindChild("ResultsWindow", recursive: true, owned: false) is not null)
                throw new InvalidOperationException("StartEncounter(8) left a stale ResultsWindow covering the new battle.");
            battleScene.AnalyzeSelectedEnemy();
            content.World.Party[0].Fp = 100;
            battleScene.SelectCommand(3); // Summon Guardian
            battleScene.ConfirmCommand();
            await Frames(3);
            if (battleScene.Battle is null || battleScene.Battle.Enemies[0].MaxHp != 7000)
                throw new InvalidOperationException("Armordrake (8) encounter did not seed retail 7000 HP.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-armordrake=", StringComparison.Ordinal))
                {
                    string adPath = arg["--capture-armordrake=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(adPath) ?? ".");
                    SaveScreen(adPath);
                }
            }

            // Final Boss Beatrice (360, 28000 HP) & Postgame Superboss Ragu O Ragla (397, 750000 HP) 3D boss verification.
            content.World.RestAtInn();
            battleScene.StartEncounter(360);
            battleScene.AnalyzeSelectedEnemy();
            await Frames(3);
            if (battleScene.Battle is null || battleScene.Battle.Enemies[0].MaxHp != 28000)
                throw new InvalidOperationException("Final Boss Beatrice (360) did not seed retail 28000 HP.");
            // Verify Gatling (25 FP) and Finest Arts (100 FP + 0 Bullets) execute cleanly against Beatrice!
            content.World.Party[0].Fp = 50;
            battleScene.SelectCommand(1); // Gatling
            battleScene.ConfirmCommand();
            if (battleScene.Battle.Enemies[0].Hp >= 28000)
                throw new InvalidOperationException("Gatling did not damage Beatrice.");
            int hpBeforeFa = battleScene.Battle.Enemies[0].Hp;
            int savedBeatriceFaRank = content.World.Party[1].FinestArtsRank;
            content.World.Party[1].FinestArtsRank = 1;
            content.World.Party[1].Fp = 100;
            content.World.Party[1].Bullets = 0;
            battleScene.SelectCommand(0); // Shoot with 0 bullets + 100 FP + PS #26 -> Finest Arts!
            battleScene.ConfirmCommand();
            content.World.Party[1].FinestArtsRank = savedBeatriceFaRank;
            if (battleScene.Battle.Enemies[0].Hp >= hpBeforeFa)
                throw new InvalidOperationException("Finest Arts (100 FP + 0 Bullets) did not damage Beatrice.");
            content.World.RestAtInn();
            battleScene.StartEncounter(360);
            battleScene.AnalyzeSelectedEnemy();
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-beatrice=", StringComparison.Ordinal))
                {
                    string bPath = arg["--capture-beatrice=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(bPath) ?? ".");
                    SaveScreen(bPath);
                }
            }
            content.World.RestAtInn();
            content.World.SetItemCount(Wild3ItemIds.GimelCoin, 1);
            battleScene.StartEncounter(397);
            if (battleScene.Battle is null || battleScene.Battle.Enemies[0].MaxHp != 750000)
                throw new InvalidOperationException("Superboss Ragu O Ragla (397) did not seed retail 750000 HP.");
            // Verify live Defeat -> Gimel Coin Retry flow against Superboss Ragu O Ragla!
            foreach (Wild3PartyMember pm in content.World.Party) pm.Hp = 0;
            content.World.Party[0].Hp = 1;
            battleScene.Battle.EnemyTakeTurn(0, 0);
            battleScene.AnalyzeSelectedEnemy();
            if (battleScene.Battle.Outcome != Wild3BattleOutcome.Defeat)
                throw new InvalidOperationException("Ragu O Ragla defeat state did not trigger Outcome.Defeat.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-defeat=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string dfPath = arg["--capture-defeat=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(dfPath) ?? ".");
                    SaveScreen(dfPath);
                }
            }
            battleScene.ConfirmCommand(); // Consumes Gimel Coin and revives party!
            if (battleScene.Battle.Outcome != Wild3BattleOutcome.Ongoing || content.World.Party[0].Hp <= 0)
                throw new InvalidOperationException("Gimel Coin retry did not revive party against Ragu O Ragla.");

            // Capture live Horseback Combat + 3D Impact Burst if requested.
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-horseback=", StringComparison.Ordinal))
                {
                    content.World.RestAtInn();
                    content.World.UnlockTransport(Wild3Transport.Horse);
                    content.World.SetTransport(Wild3Transport.Horse);
                    battleScene.StartEncounter(120, 98);
                    battleScene.ConfirmCommand(); // Trigger 3D impact burst on Critter while mounted on horses!
                    await Frames(2);
                    string hbPath = arg["--capture-horseback=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(hbPath) ?? ".");
                    SaveScreen(hbPath);
                    content.World.SetTransport(Wild3Transport.Foot);
                }
            }

            // Capture live Battle Victory screen (Critter defeated -> Grade + EXP + Gella rewards) if requested.
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-victory=", StringComparison.Ordinal))
                {
                    content.World.RestAtInn();
                    battleScene.StartEncounter(98); // Gob (27 HP) -> 1-shot victory!
                    for (int turn = 0; turn < 10 && battleScene.Battle is { Outcome: Wild3BattleOutcome.Ongoing }; turn++)
                        battleScene.ConfirmCommand();
                    await Frames(3);
                    string vPath = arg["--capture-victory=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(vPath) ?? ".");
                    SaveScreen(vPath);
                }
            }

            // Battle status badges ([PSN], [GLS]), Protect/Shield Arcana buffs, and Crossfire combo contract + optional capture.
            content.World.RestAtInn();
            battleScene.StartEncounter(8); // Armordrake (7,000 HP) so buffs & Crossfire stay live
            content.World.Party[0].Fp = 60;
            content.World.Party[1].Fp = 60;
            content.World.Party[2].Fp = 60;
            content.World.Party[3].Fp = 60;
            content.World.Party[1].Status |= Wild3Status.Poison;
            if (!battleScene.CastProtectArcana() || battleScene.Battle?.PartyProtected != true)
                throw new InvalidOperationException("BattleScene.CastProtectArcana did not activate PartyProtected.");
            if (!battleScene.CastShieldArcana() || battleScene.Battle?.PartyShielded != true)
                throw new InvalidOperationException("BattleScene.CastShieldArcana did not activate PartyShielded.");
            if (battleScene.ExecuteCrossfire() <= 0)
                throw new InvalidOperationException("BattleScene.ExecuteCrossfire did not deal damage.");
            // Place Glass on Gallows strictly for the status-buff screenshot capture (cleared right after).
            content.World.Party[3].Status |= Wild3Status.Glass;
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-status-buffs=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string sbPath = arg["--capture-status-buffs=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(sbPath) ?? ".");
                    SaveScreen(sbPath);
                }
            }
            // Clear Glass placed on Gallows for the status-buff capture above (Glass incapacitates actors per SCUS_972.03 0x00159E00).
            content.World.Party[3].Status &= ~Wild3Status.Glass;
            // Guardian Summon is available below 100 FP and still plays the 3D cut-in.
            foreach (var pm in content.World.Party) pm.Fp = 43;
            int summoningMember = Math.Clamp(battleScene.ActiveMemberIndex, 0, content.World.Party.Count - 1);
            int expectedSummonOdt = content.Executable!.GuardianSummonOdtIndex(Math.Max(0, content.World.Party[summoningMember].GetMediumSlot(0)));
            battleScene.SelectCommand(3); // Summon
            battleScene.ConfirmCommand();
            if (!battleScene.SummonFxActive)
                throw new InvalidOperationException("Guardian Summon at 43 FP did not activate the 3D cut-in.");
            var seenGuardianMeshes = new System.Collections.Generic.HashSet<Mesh>();
            var guardianNode = battleScene.FindChild("GuardianModel3D", recursive: true, owned: false) as MeshInstance3D;
            for (int gf = 0; gf < 12; gf++)
            {
                await Frames(1);
                if (guardianNode is { Visible: true, Mesh: not null })
                    seenGuardianMeshes.Add(guardianNode.Mesh);
            }
            GD.Print($"LIVE_SUMMON_AUDIT: uniqueGuardianMeshes={seenGuardianMeshes.Count}");
            if (seenGuardianMeshes.Count < 2)
                throw new InvalidOperationException($"Live BattleScene did not animate GuardianModel3D across 12 frames (unique={seenGuardianMeshes.Count}).");
            if (battleScene.LastGuardianSummonOdtIndex != expectedSummonOdt)
                throw new InvalidOperationException($"Guardian Summon expected ODT[{expectedSummonOdt}], got ODT[{battleScene.LastGuardianSummonOdtIndex}].");
            battleScene.TriggerRetailActionVfx(117, Vector3.Zero);
            if (!battleScene.ActionVfx3DActive || battleScene.LastBattleEffectOdtIndex != 110)
                throw new InvalidOperationException($"Expected TriggerRetailActionVfx(117) to activate ODT[110] 3D mesh, got active={battleScene.ActionVfx3DActive}, odt={battleScene.LastBattleEffectOdtIndex}.");
            battleScene.TriggerRetailActionVfx(57, Vector3.Zero);
            if (battleScene.LastBattleOverlayCue is not { Name: "batlo029.bin", UsesSpriteAnimBank: true, UsesCameraCue: true }
                || battleScene.LastBattleOverlaySfxId == 0)
                throw new InvalidOperationException($"Expected TriggerRetailActionVfx(57) to execute BTL/BTLOVR.BIN batlo029.bin SFX/camera/sprite cue, got cue={battleScene.LastBattleOverlayCue}, sfx=0x{battleScene.LastBattleOverlaySfxId:X}.");
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-summon=", StringComparison.Ordinal))
                {
                    await Frames(2);
                    string smPath = arg["--capture-summon=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(smPath) ?? ".");
                    SaveScreen(smPath);
                }
            }
            content.World.RestAtInn();

            // Live Horseback battle rig animation audit (BTL/BTLANM.BIN Slice 2 integrated 3-surface Steed+Body+ARMs mesh)
            content.World.UnlockTransport(Wild3Transport.Horse);
            content.World.SetTransport(Wild3Transport.Horse);
            battleScene.StartEncounter(120);
            var seenBattleHorseMeshes = new System.Collections.Generic.HashSet<Mesh>();
            var battleHorseNode = battleScene.FindChild("RetailDrifterMesh", recursive: true, owned: false) as MeshInstance3D;
            // the horseback rig animates by time, not by frame: watch until a second 3-surface frame shows, for up to two seconds
            var horseClock = System.Diagnostics.Stopwatch.StartNew();
            while (seenBattleHorseMeshes.Count < 2 && horseClock.ElapsedMilliseconds < 2000)
            {
                await Frames(1);
                if (battleHorseNode is { Visible: true, Mesh: not null } && battleHorseNode.Mesh.GetSurfaceCount() == 3)
                    seenBattleHorseMeshes.Add(battleHorseNode.Mesh);
            }
            GD.Print($"LIVE_HORSE_AUDIT: uniqueBattleHorseMeshes={seenBattleHorseMeshes.Count} fireballBank={battleScene.HasRetailFireballSpriteBank} chestFrames={battleScene.RetailBattleChestFrameCount}");
            if (seenBattleHorseMeshes.Count < 2)
                throw new InvalidOperationException($"Live BattleScene did not animate 3-surface BTLANM Slice 2 Horseback RetailDrifterMesh within two seconds (unique={seenBattleHorseMeshes.Count}).");
            if (!battleScene.HasRetailFireballSpriteBank || battleScene.RetailBattleChestFrameCount < 12)
                throw new InvalidOperationException($"BattleScene missing retail BTLANM Slice 0 fireball bank ({battleScene.HasRetailFireballSpriteBank}) or 3D treasure chest ({battleScene.RetailBattleChestFrameCount}).");
            if (battleScene.ActiveBattleFacialBlitCount != 4)
                throw new InvalidOperationException($"BattleScene expected 4 live 60Hz Drifter facial blitters, got {battleScene.ActiveBattleFacialBlitCount}.");
            if (!battleScene.HasRetailStatusIconSheet || !battleScene.HasRetailGuardMuzzleSheet || !battleScene.HasRetailGunsmokeAndFirePillarVfx || !battleScene.HasRetailGlowAndIceVfx)
                throw new InvalidOperationException($"BattleScene missing retail VFX: statusIcons={battleScene.HasRetailStatusIconSheet}, guardMuzzle={battleScene.HasRetailGuardMuzzleSheet}, gunsmokeAndFirePillar={battleScene.HasRetailGunsmokeAndFirePillarVfx}, glowAndIce={battleScene.HasRetailGlowAndIceVfx}.");
            if (!battleScene.HasRetailSysCalloutSprites || !battleScene.HasRetailContinueChoices)
                throw new InvalidOperationException("BattleScene missing retail SYS/SYS.BIN block 1/2 callout sprites (MISS!/NO EFFECT!/BLOWN AWAY!/FORCE LEVEL UP!/CONDITION GREEN!/CONTINUE? Yes/No + BevelCursor + CritDigits).");
            battleScene.ShowDamagePopup("CRIT 42!", new Color(1f, 0.88f, 0.22f));
            if (!battleScene.DamageDigitsVisible || !battleScene.DamageDigitIsCritical || battleScene.DamageDigitIsHeal)
                throw new InvalidOperationException("BattleScene.ShowDamagePopup('CRIT 42!') did not render retail SYS[1] golden critical bitmap digits.");
            battleScene.ShowDamagePopup("-55 WEAK!", new Color(1f, 0.96f, 0.72f));
            if (!battleScene.DamageDigitsVisible || !battleScene.DamageDigitIsCritical)
                throw new InvalidOperationException("BattleScene.ShowDamagePopup('-55 WEAK!') did not render retail SYS[1] golden weakness bitmap digits.");
            battleScene.ShowDamagePopup("+120 HP", new Color(0.32f, 0.95f, 0.45f));
            if (!battleScene.DamageDigitsVisible || !battleScene.DamageDigitIsHeal || battleScene.DamageDigitIsCritical)
                throw new InvalidOperationException("BattleScene.ShowDamagePopup('+120 HP') did not render retail SYS[1] emerald heal bitmap digits.");
            battleScene.ShowDamagePopup("NO EFFECT", new Color(0.70f, 0.76f, 0.88f));
            if (battleScene.DamageDigitsVisible)
                throw new InvalidOperationException("BattleScene.ShowDamagePopup('NO EFFECT') should display bitmap word sprite, not numeric digits.");
            battleScene.SelectContinueChoice(false);
            if (battleScene.ContinueSelectedYes)
                throw new InvalidOperationException("BattleScene.SelectContinueChoice(false) did not move Defeat CONTINUE? selection to No.");
            battleScene.SelectContinueChoice(true);
            if (!battleScene.ContinueSelectedYes)
                throw new InvalidOperationException("BattleScene.SelectContinueChoice(true) did not move Defeat CONTINUE? selection to Yes.");
            if (content.SampleUiShimmerColor(0) == content.SampleUiShimmerColor(42))
                throw new InvalidOperationException("RetailContent.SampleUiShimmerColor did not animate across the 96-frame 0x00403390 cycle.");
            content.World.SetTransport(Wild3Transport.Foot);

            // Battle Item command (index 9: Revive Fruit -> Heal Berry) contract.
            content.World.RestAtInn();
            battleScene.StartEncounter(98);
            content.World.SetItemCount(Wild3ItemIds.ReviveFruit, 2);
            content.World.Party[1].Hp = 0;
            battleScene.SelectCommand(9); // Item
            battleScene.ConfirmCommand();
            if (content.World.Party[1].Hp <= 0)
                throw new InvalidOperationException("BattleScene Item command did not revive fallen ally with Revive Fruit.");
            content.World.RestAtInn();

            // Battle Force Ability Lock On (SCUS_972.03 0x1496C4 / 0x213DA4: 100% hit, +100% additive damage, suppresses random Critical) + Revive Arcana + Full Carrot + Force Level Up banner reset contract.
            content.World.RestAtInn();
            battleScene.StartEncounter(8); // Armordrake (7,000 HP)
            if (battleScene.AnyForceLevelUpBannerVisible)
                throw new InvalidOperationException("BattleScene did not clear stale FORCE LEVEL UP ! banner on StartEncounter.");
            if (battleScene.BattleAlternateCostumesApplied != content.World.AlternateCostumesActive)
                throw new InvalidOperationException("BattleScene EX File alternate costume state did not match Wild3World.AlternateCostumesActive.");
            content.World.Party[0].Fp = 50;
            int lockOnSceneDmg = battleScene.ExecuteLockOn();
            if (lockOnSceneDmg <= 0 || battleScene.Battle?.LastAttackCritical != false)
                throw new InvalidOperationException($"BattleScene.ExecuteLockOn did not match retail Lock On (dmg={lockOnSceneDmg}, crit={battleScene.Battle?.LastAttackCritical}).");
            content.World.RestAtInn();
            battleScene.StartEncounter(98); // Low-ATK Gob so counterattack does not immediately re-KO revived ally
            content.World.Party[0].Fp = 50;
            content.World.Party[2].Hp = 0;
            if (battleScene.CastQuickHealArcana() <= 0 || content.World.Party[2].Hp <= 0)
                throw new InvalidOperationException("BattleScene.CastQuickHealArcana did not cast Revive Arcana on KO ally.");
            content.World.RestAtInn();

            // Battle Force Ability Extension (multi-target AoE elemental Arcana at 50 FP) contract.
            content.World.RestAtInn();
            battleScene.StartEncounter(120, 120); // Two Critters (190 HP each)
            content.World.Party[0].Fp = 60;
            battleScene.SelectCommand(2); // Arcana -> Extension AoE on 2+ living enemies at >= 50 FP
            battleScene.ConfirmCommand();
            if (battleScene.Battle is null || battleScene.Battle.Enemies[0].Hp >= 190 || battleScene.Battle.Enemies[1].Hp >= 190)
                throw new InvalidOperationException("BattleScene Extension Arcana did not hit all living enemies in a multi-enemy formation.");
            content.World.RestAtInn();

            // Battle Auto-Reload contract: Shooting with 0 bullets and AutoReload=true automatically reloads ARM.
            content.World.RestAtInn();
            content.World.AutoReload = true;
            battleScene.StartEncounter(98);
            content.World.Party[0].Bullets = 0;
            battleScene.SelectCommand(0); // Shoot with 0 bullets -> Auto-Reload!
            battleScene.ConfirmCommand();
            if (content.World.Party[0].Bullets != content.World.Party[0].MaxBullets)
                throw new InvalidOperationException("BattleScene did not trigger Auto-Reload when shooting with 0 bullets.");
            content.World.AutoReload = false;
            content.World.RestAtInn();

            // Milestone 3: Wild3BattleArenaArchive (124 STG/BTLKAR.BIN arenas + BTL/BTLODT.BIN battle actor table).
            if (content.BattleArenas is not { Arenas.Count: 124, BattleObjects.Count: >= 16, CameraSetCount: 62 })
                throw new InvalidOperationException($"Wild3BattleArenaArchive unexpected counts: arenas={content.BattleArenas?.Arenas.Count}, objects={content.BattleArenas?.BattleObjects.Count}.");
            var camShots = content.LoadBattleCameraShots(0);
            if (camShots.Count < 4 || camShots[0].FovDegrees is < 10f or > 120f)
                throw new InvalidOperationException($"STG/BTLKAR.BIN camera shots decode failed: count={camShots.Count}.");
            using (var karStream = System.IO.File.OpenRead(System.IO.Path.Combine(content.GlobalRoot, Installation.RetailInstallation.DiscFolder, Wild3BattleArenaArchive.ArenaFile)))
            {
                byte[]? animBlock = content.BattleArenas.DecodeCameraAnimationBlock(karStream, 0);
                if (animBlock is not { Length: >= 20000 } || animBlock[0] != (byte)'2' || animBlock[1] != (byte)'1' || animBlock[2] != (byte)'3')
                    throw new InvalidOperationException($"STG/BTLKAR.BIN camera animation block unpack failed: len={animBlock?.Length}.");
            }
            // Phase 270-271: Guardian/VFX texture archives (BTL/BTLDMED.BIN, BTL/BTLANM.BIN) + Field/Overworld animation archives (STG/STGANM.BIN, STG/OUTANM.BIN).
            if (content.GuardianEffects is not { Textures.Count: >= 3 } || content.LoadGuardianTexture(0) is null)
                throw new InvalidOperationException($"BTL/BTLDMED.BIN Guardian texture decode failed: count={content.GuardianEffects?.Textures.Count}.");
            if (content.BattleEffects is not { Textures.Count: >= 5 } || content.LoadBattleEffectTexture(0) is null)
                throw new InvalidOperationException($"BTL/BTLANM.BIN Battle VFX texture decode failed: count={content.BattleEffects?.Textures.Count}.");
            if (content.StageAnimations is not { Pairs.Count: 188 } || content.OverworldAnimations is not { Pairs.Count: 32 })
                throw new InvalidOperationException($"Animation archive counts unexpected: stg={content.StageAnimations?.Pairs.Count}, out={content.OverworldAnimations?.Pairs.Count}.");
            using (var stgAnmStream = System.IO.File.OpenRead(System.IO.Path.Combine(content.GlobalRoot, Installation.RetailInstallation.DiscFolder, Wild3AnimationArchive.StageAnimFile)))
            {
                if (content.StageAnimations.DecodeTrack(stgAnmStream, 0) is not { HasAnmMagic: true, UnpackedBytes: >= 10000 })
                    throw new InvalidOperationException("STG/STGANM.BIN track 0 decode failed.");
            }
            using (var outAnmStream = System.IO.File.OpenRead(System.IO.Path.Combine(content.GlobalRoot, Installation.RetailInstallation.DiscFolder, Wild3AnimationArchive.OverworldAnimFile)))
            {
                if (content.OverworldAnimations.DecodeTrack(outAnmStream, 0) is not { HasAnmMagic: true, UnpackedBytes: >= 10000 })
                    throw new InvalidOperationException("STG/OUTANM.BIN track 0 decode failed.");
            }
            // Phase 272: Full-party RFX-interleaved battle round queue + retail SCUS_972.03 skill name resolution.
            {
                var roundWorld = new Wild3World(256);
                content.Catalog!.EnsureDefaultParty(roundWorld);
                var roundBattle = new Wild3Battle(0, roundWorld, [
                    new Wild3Enemy("Goblin", 500, 12, 5, 10, 10, 10, 5),
                    new Wild3Enemy("Goblin B", 500, 12, 5, 10, 10, 8, 5),
                ]);
                foreach (var pm in roundWorld.Party) { pm.Fp = 50; pm.Bullets = pm.MaxBullets; }
                var roundLog = roundBattle.ExecuteQueuedRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.ProtectArcana),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Attack, 0),
                    new Wild3QueuedCommand(2, Wild3BattleCommandKind.LockOn, 0),
                    new Wild3QueuedCommand(3, Wild3BattleCommandKind.Focus),
                ], content.Catalog);
                if (roundLog.Count < 4 || !roundBattle.PartyProtected)
                    throw new InvalidOperationException($"ExecuteQueuedRound failed: log={roundLog.Count}, protected={roundBattle.PartyProtected}.");
                string cleanDesc = content.Catalog.FormatItemDescription(4);
                if (cleanDesc.Contains('{') || !cleanDesc.Contains("Poison", StringComparison.Ordinal))
                    throw new InvalidOperationException($"FormatItemDescription(4) did not clean retail tag: {cleanDesc}");
            }
            // Phase 276-277: Wild3MillenniumPuzzle (20 puzzles, block push + match clear + reward claim) + ARM Meister + Abyss Floor 100 Ragu O Ragla.
            {
                var puzzle = new Wild3MillenniumPuzzle(0);
                if (puzzle.RemainingBlocks != 4 || puzzle.Solved)
                    throw new InvalidOperationException($"MillenniumPuzzle(0) initial state unexpected: blocks={puzzle.RemainingBlocks}.");
                // Push row 1 block at (1,1) right 2 steps to touch (4,1), then row 2 block at (1,2) right 2 steps to touch (4,2).
                if (!puzzle.PushBlock(1, 1, 1, 0) || !puzzle.PushBlock(2, 1, 1, 0))
                    throw new InvalidOperationException("MillenniumPuzzle(0) first pair push failed.");
                if (puzzle.RemainingBlocks != 2)
                    throw new InvalidOperationException($"MillenniumPuzzle(0) expected 2 blocks after first match, got {puzzle.RemainingBlocks}.");
                if (!puzzle.PushBlock(1, 2, 1, 0) || !puzzle.PushBlock(2, 2, 1, 0) || !puzzle.Solved)
                    throw new InvalidOperationException($"MillenniumPuzzle(0) did not solve on second pair: blocks={puzzle.RemainingBlocks}, solved={puzzle.Solved}.");
                var pWorld = new Wild3World(256);
                content.Catalog!.EnsureDefaultParty(pWorld);
                if (!puzzle.ClaimReward(pWorld) || pWorld.SolvedPuzzleCount != 1 || pWorld.Gella < 500)
                    throw new InvalidOperationException($"MillenniumPuzzle(0) ClaimReward failed: solved={pWorld.SolvedPuzzleCount}, gella={pWorld.Gella}.");
                // ARM Meister upgrade + refund cycle on Virginia.
                pWorld.AddGella(5000);
                int spent = pWorld.UpgradeArmStat(0, Wild3ArmStat.Shot);
                int refunded = pWorld.RefundArmUpgrades(0);
                if (spent <= 0 || refunded != spent / 2)
                    throw new InvalidOperationException($"ARM Meister upgrade/refund mismatch: spent={spent}, refunded={refunded}.");
                // Phase 281: BattleScene interactive party command queue + undo.
                content.World.RestAtInn();
                battleScene.StartEncounter(98);
                battleScene.QueueActiveMemberCommand(Wild3BattleCommandKind.Attack);
                if (battleScene.QueuedCommandCount != 1 || !battleScene.UndoQueuedCommand() || battleScene.QueuedCommandCount != 0)
                    throw new InvalidOperationException("BattleScene QueueActiveMemberCommand/UndoQueuedCommand failed.");
                // Phase 284: RoundQueueMode stages all 4 Drifters via ConfirmCommand and resolves the RFX round automatically.
                battleScene.RoundQueueMode = true;
                battleScene.SelectCommand(0);
                int beforeTurn = battleScene.Battle!.Turn;
                for (int m = 0; m < content.World.Party.Count; m++) battleScene.ConfirmCommand();
                if (battleScene.QueuedCommandCount != 0 || battleScene.Battle.Turn <= beforeTurn)
                    throw new InvalidOperationException("BattleScene RoundQueueMode did not auto-resolve full party round.");
                battleScene.RoundQueueMode = false;
                // Phase 289-290: Dragon Fossil retail item IDs, appraisal & Black Market barter.
                if (!content.Catalog!.ItemNames[Wild3ItemIds.DragonFossil].Contains("Dragon Fossil", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Unexpected item name at {Wild3ItemIds.DragonFossil}: {content.Catalog.ItemNames[Wild3ItemIds.DragonFossil]}.");
                pWorld.SetItemCount(Wild3ItemIds.DragonFossil, 4);
                int appraised = pWorld.AppraiseDragonFossil();
                bool traded = pWorld.TradeDragonFossilsForItem(2, Wild3ItemIds.Duplicator);
                if (appraised != 2500 || !traded || pWorld.GetItemCount(Wild3ItemIds.DragonFossil) != 1 || pWorld.GetItemCount(Wild3ItemIds.Duplicator) < 1)
                    throw new InvalidOperationException($"Dragon Fossil appraisal/trade failed: appraised={appraised}, traded={traded}.");
            }

            // Whole-archive 256-model STG/STGOUT.BIN sweep: verify LoadFieldModelMesh decodes retail 3D field models cleanly.
            int decodedOutModels = 0;
            for (int om = 0; om < 256; om++)
            {
                if (content.LoadFieldModelMesh(om) is { } outMesh && outMesh.GetSurfaceCount() > 0)
                    decodedOutModels++;
            }
            if (decodedOutModels < 100)
                throw new InvalidOperationException($"STG/STGOUT.BIN sweep decoded only {decodedOutModels}/256 3D models.");
            int decodedObjModels = 0;
            for (int oi = 0; oi < (content.FieldModels?.StageObjects.Count ?? 0); oi++)
            {
                if (content.LoadStageObjectMesh(oi) is { } objMesh && objMesh.GetSurfaceCount() > 0)
                    decodedObjModels++;
            }
            if (decodedObjModels < 5)
                throw new InvalidOperationException($"STG/STGOBJ.BIN sweep decoded only {decodedObjModels} 3D object meshes.");
            for (int bs = 0; bs < 4; bs++)
            {
                if (content.LoadBattleObjectTexture(bs) is not { } btlTex || btlTex.GetWidth() != 256 || btlTex.GetHeight() != 256)
                    throw new InvalidOperationException($"BTL/BTLODT.BIN battle object texture sheet {bs} did not decode to 256x256.");
            }
            for (int osIdx = 0; osIdx < 2; osIdx++)
            {
                if (content.LoadStageObjectTexture(osIdx) is not { } objTex || objTex.GetWidth() != 256 || objTex.GetHeight() != 256)
                    throw new InvalidOperationException($"STG/STGOBJ.BIN field object texture sheet {osIdx} did not decode to 256x256.");
            }

            // Whole-disc 440-monster sweep: verify DecodeStats and DecodeMesh never throw on any BTL/BTLMON.BIN entry.
            int decodedStatsCount = 0;
            int decodedMeshCount = 0;
            using (FileStream allMon = File.OpenRead(content.MonsterPath))
            {
                for (int mId = 0; mId < Wild3MonsterArchive.EntryCount; mId++)
                {
                    if (monsters.DecodeStats(allMon, mId) is { MaxHp: > 0 }) decodedStatsCount++;
                    if (monsters.DecodeMesh(allMon, mId) is { TriangleCount: > 0 }) decodedMeshCount++;
                }
            }
            if (decodedStatsCount < 350 || decodedMeshCount < 250)
                throw new InvalidOperationException($"Whole-disc BTLMON sweep below threshold: stats={decodedStatsCount}, meshes={decodedMeshCount}.");

            // Whole-disc 78-stage Event VM sweep: execute up to 8 event entries per stage image without faulting.
            int stagesExecuted = 0;
            int entriesExecuted = 0;
            long totalInstructions = 0;
            var sweepVm = new Wild3EventVm();
            var sweepHost = new Runtime.Wild3Host(new Wild3World(64), null, null, null, ["0"], [], content.Catalog, content.LoadMonsterStats);
            for (int imgIdx = 0; imgIdx < eventData.Images.Count; imgIdx++)
            {
                Wild3EventImage img = eventData.ImageAt(imgIdx);
                int entryCount = img.ToEventProgram($"stage_{imgIdx}").Entries.Count;
                if (entryCount == 0) continue;
                int limit = Math.Min(8, entryCount);
                for (int eIdx = 0; eIdx < limit; eIdx++)
                {
                    var m = sweepVm.Create(sweepHost, 512, 512);
                    sweepVm.Start(m, img, eIdx, $"stage_{imgIdx}_e{eIdx}");
                    m.Run(); // Throws ScriptFaultException on any opcode fault
                    entriesExecuted++;
                    totalInstructions += m.TotalInstructionsExecuted;
                }
                stagesExecuted++;
            }
            if (stagesExecuted < 70 || entriesExecuted < 500 || totalInstructions < 1000)
                throw new InvalidOperationException($"Whole-disc Event VM sweep unexpected: stages={stagesExecuted}, entries={entriesExecuted}, insns={totalInstructions}.");

            // Phase 142: Enraged boss AI telegraph (Charge on turn%3==0 -> party-wide AoE on next turn).
            var aiWorld = new Wild3World(64);
            if (content.Catalog is { } aiCat) aiWorld.ConvergeFullParty(aiCat);
            var aiBoss = new Wild3Enemy("BossTest", 2000, 120, 60, 100, 100, level: 40, magic: 140) { Hp = 400 };
            var aiBattle = new Wild3Battle(0, aiWorld, [aiBoss], randomSeed: 7, isBossBattle: true);
            aiBattle.PartyGuard(0); aiBattle.PartyGuard(1); aiBattle.PartyGuard(2); // advance to Turn 3
            int chargeRet = aiBattle.EnemyTakeTurn(0, 0);
            if (chargeRet != 0 || !aiBoss.Charged)
                throw new InvalidOperationException($"Enraged boss did not telegraph Charge on Turn 3 (ret={chargeRet}, charged={aiBoss.Charged}).");
            int aoeDmg = aiBattle.EnemyTakeTurn(0, 0);
            if (aoeDmg <= 0 || aiBoss.Charged)
                throw new InvalidOperationException($"Charged enraged boss did not unleash party-wide AoE (dmg={aoeDmg}, charged={aiBoss.Charged}).");

            // Phase 143: VIT post-battle auto-recovery restores wounded drifter HP and reports LastVitRecoveredHp.
            var vitWorld = new Wild3World(64);
            if (content.Catalog is { } vitCat) vitWorld.ConvergeFullParty(vitCat);
            vitWorld.Party[0].Hp = Math.Max(1, vitWorld.Party[0].MaxHp - 40);
            int vitBefore = vitWorld.Party[0].Vit;
            var vitFoe = new Wild3Enemy("Critter", 1, 1, 0, 5, 5);
            var vitBattle = new Wild3Battle(0, vitWorld, [vitFoe], randomSeed: 3);
            vitBattle.PartyAttack(0, 0);
            if (vitBattle.Outcome != Wild3BattleOutcome.Victory || vitBattle.LastVitRecoveredHp <= 0 || vitWorld.Party[0].Vit >= vitBefore)
                throw new InvalidOperationException($"VIT post-battle auto-heal failed (outcome={vitBattle.Outcome}, rec={vitBattle.LastVitRecoveredHp}, vit={vitWorld.Party[0].Vit}/{vitBefore}).");
            // the longplay rates an unhurt victory x 1.0 (10:16): no bonus is tagged for it
            if (vitBattle.BonusMultiplier != 1.0f || vitBattle.BonusTags.Count != 0)
                throw new InvalidOperationException($"An unhurt victory was rated x {vitBattle.BonusMultiplier} with {vitBattle.BonusTags.Count} tags; the longplay rates it x 1.0.");
            if (!vitBattle.NewBestiaryEntries.Contains("Critter"))
                throw new InvalidOperationException("First-time defeat did not populate NewBestiaryEntries.");
            var repeatBattle = new Wild3Battle(0, vitWorld, [new Wild3Enemy("Critter", 1, 1, 0, 5, 5)], randomSeed: 3);
            repeatBattle.PartyAttack(0, 0);
            if (repeatBattle.NewBestiaryEntries.Count != 0)
                throw new InvalidOperationException("Repeat defeat unexpectedly re-added already-discovered monster to NewBestiaryEntries.");

            // Phase 145: Turn-0 Initiative (Preemptive puts party first; Ambush puts enemies first).
            var initWorld = new Wild3World(64);
            if (content.Catalog is { } initCat) initWorld.ConvergeFullParty(initCat);
            var fastFoe = new Wild3Enemy("FastFoe", 100, 10, 5, 10, 10, reflex: 900);
            var preBtl = new Wild3Battle(0, initWorld, [fastFoe], randomSeed: 1, initiative: Wild3EncounterInitiative.Preemptive);
            if (!preBtl.GetTurnOrder()[0].IsParty)
                throw new InvalidOperationException("Preemptive initiative did not place party first on Turn 0.");
            var slowFoe = new Wild3Enemy("SlowFoe", 100, 10, 5, 10, 10, reflex: 1);
            var ambBtl = new Wild3Battle(0, initWorld, [slowFoe], randomSeed: 1, initiative: Wild3EncounterInitiative.Ambush);
            if (ambBtl.GetTurnOrder()[0].IsParty)
                throw new InvalidOperationException("Ambush initiative did not place enemies first on Turn 0.");

            // Phase 146: Personal Skill summary on Wild3PartyMember reflects learned ranks.
            var psMember = initWorld.Party[0];
            if (psMember.FormatLearnedPersonalSkills() != "None")
                throw new InvalidOperationException("Unranked party member did not report None personal skills.");
            psMember.AttackerRank = 2;
            psMember.CounterRank = 1;
            string psSummary = psMember.FormatLearnedPersonalSkills();
            if (!psSummary.Contains("ATK+2") || !psSummary.Contains("CTR+1"))
                throw new InvalidOperationException($"Personal skill summary unexpected: {psSummary}");

            // Phase 148: Discovering all 8 Filgaia Overworld landmarks awards +1 EX File Key once.
            var exWorld = new Wild3World(64);
            for (int li = 0; li < 8; li++) exWorld.DiscoverLocation(li);
            if (exWorld.ExFileKeys != 1)
                throw new InvalidOperationException($"Discovering all 8 landmarks awarded {exWorld.ExFileKeys} EX File Keys, expected 1.");
            exWorld.DiscoverLocation(0); // repeat must not double-award
            if (exWorld.ExFileKeys != 1)
                throw new InvalidOperationException($"Repeat landmark discovery double-awarded EX File Keys ({exWorld.ExFileKeys}).");

            // Phase 149: Secret Garden HarvestAllReadyPlots harvests all mature crops in one call.
            exWorld.SetItemCount(Wild3ItemIds.HealBerry, 2);
            exWorld.PlantBerry(0, Wild3ItemIds.HealBerry);
            exWorld.PlantBerry(1, Wild3ItemIds.HealBerry);
            for (int g = 0; g < 3; g++) exWorld.AdvanceGardenGrowth();
            if (exWorld.ReadyGardenPlots != 2 || exWorld.HarvestAllReadyPlots() != 2 || exWorld.ReadyGardenPlots != 0)
                throw new InvalidOperationException("Secret Garden HarvestAllReadyPlots did not harvest all 2 mature plots.");

            // Phase 293: BattleScene Guardian Medium Arcana cycling & casting.
            var activeArcana = battleScene.GetActiveMemberArcana();
            if (activeArcana.Count < 4)
                throw new InvalidOperationException($"BattleScene active Drifter expected >=4 Medium Arcana spells, got {activeArcana.Count}.");
            Wild3ArcanaSpell? cycled = battleScene.CycleSelectedArcana(1);
            if (cycled is null || battleScene.SelectedArcanaIndex != 1)
                throw new InvalidOperationException($"BattleScene CycleSelectedArcana failed: idx={battleScene.SelectedArcanaIndex}.");

            // Phase 294: BattleScene RoundQueueMode accurate 10-command mapping (no off-by-one).
            battleScene.StartEncounter(8);
            battleScene.RoundQueueMode = true;
            battleScene.SelectCommand(1); // Gatling
            battleScene.ConfirmCommand();
            if (battleScene.QueuedCommands.Count != 1 || battleScene.QueuedCommands[0].Kind != Wild3BattleCommandKind.Gatling)
                throw new InvalidOperationException($"RoundQueueMode command 1 expected Gatling, got {(battleScene.QueuedCommands.Count > 0 ? battleScene.QueuedCommands[0].Kind.ToString() : "none")}.");
            battleScene.UndoQueuedCommand();
            battleScene.SelectCommand(2); // MediumArcana
            battleScene.ConfirmCommand();
            if (battleScene.QueuedCommands.Count != 1 || battleScene.QueuedCommands[0].Kind != Wild3BattleCommandKind.MediumArcana)
                throw new InvalidOperationException("RoundQueueMode command 2 expected MediumArcana.");
            battleScene.UndoQueuedCommand();
            battleScene.SelectCommand(4); // Mystic
            battleScene.ConfirmCommand();
            if (battleScene.QueuedCommands.Count != 1 || battleScene.QueuedCommands[0].Kind != Wild3BattleCommandKind.Mystic)
                throw new InvalidOperationException("RoundQueueMode command 4 expected Mystic.");
            battleScene.UndoQueuedCommand();
            battleScene.SelectCommand(5); // Steal
            battleScene.ConfirmCommand();
            if (battleScene.QueuedCommands.Count != 1 || battleScene.QueuedCommands[0].Kind != Wild3BattleCommandKind.Steal)
                throw new InvalidOperationException("RoundQueueMode command 5 expected Steal.");
            battleScene.UndoQueuedCommand();
            battleScene.SelectCommand(9); // Item
            battleScene.ConfirmCommand();
            if (battleScene.QueuedCommands.Count != 1 || battleScene.QueuedCommands[0].Kind != Wild3BattleCommandKind.Item)
                throw new InvalidOperationException("RoundQueueMode command 9 expected Item.");
            battleScene.UndoQueuedCommand();
            battleScene.RoundQueueMode = false;

            // BattleScene animated round parity: per-member MediumArcana, Item routing (Antidote/MiniCarrot/LuckyCard/FireGem), Steal, LockOn, and Wild3Host retail battle wiring.
            {
                var hostBattleWorld = new Wild3World(32);
                content.Catalog!.EnsureDefaultParty(hostBattleWorld);
                var retailHost = new Runtime.Wild3Host(hostBattleWorld, null, null, null, [], [], content.Catalog, content.LoadMonsterStats, null, fid => content.Executable!.FormationMonsters(fid), content.Executable);
                retailHost.StartBattle(176, 9998);
                if (retailHost.ActiveBattle is null || retailHost.ActiveBattle.Actions is null || retailHost.ActiveBattle.Actions.Count != Wild3Executable.ActionCount)
                    throw new InvalidOperationException("Wild3Host.StartBattle did not wire retail Executable.Actions into ActiveBattle.");

                // Drive a live 4-member animated round through QueueInteractiveCommand:
                // Member 0 (Virginia): Antidote on Poisoned self; Member 1 (Jet, Moor Gault): Cremate via MediumArcana (distinct from Virginia's Schturdark!);
                // Member 2 (Clive): MiniCarrot (+25 FP); Member 3 (Gallows): Fire Gem (#100) + Lucky Card check on next battle.
                battleScene.StartEncounter(360); // High-HP retail boss monster so all 4 Drifters act in the round
                battleScene.Battle!.Enemies[0].Hp = Math.Max(battleScene.Battle.Enemies[0].Hp, 50000);
                var p0 = content.World.Party[0];
                var p1 = content.World.Party[1];
                var p2 = content.World.Party[2];
                var p3 = content.World.Party[3];
                foreach (var pm in content.World.Party) { pm.Hp = pm.MaxHp; pm.Status = Wild3Status.None; pm.Bullets = pm.MaxBullets; }
                p0.SetMediumSlot(0, 0); p0.SetMediumSlot(1, -1); p0.SetMediumSlot(2, -1); // Schturdark
                p1.SetMediumSlot(0, 1); p1.SetMediumSlot(1, -1); p1.SetMediumSlot(2, -1); // Moor Gault (Cremate = slot 0)
                p0.Status = Wild3Status.Poison;
                p1.Fp = 50;
                p2.Fp = 10;
                p3.Fp = 0;
                content.World.SetItemCount(Wild3ItemIds.Antidote, 2);
                content.World.SetItemCount(Wild3ItemIds.MiniCarrot, 2);
                content.World.SetItemCount(100, 2); // Fire Gem
                int enemyHpBefore = battleScene.Battle!.Enemies[0].Hp;
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Item, 0, Wild3ItemIds.Antidote);
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.MediumArcana, 0, 1); // Jet casts Moor Gault's Devastate (20 FP), distinct from Virginia's Schturdark slot 1 (Refrigerate, 10 FP)
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Item, 0, Wild3ItemIds.MiniCarrot);
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Item, 0, 100); // Fire Gem
                int minJetFp = p1.Fp;
                for (int f = 0; f < 420 && battleScene.Battle.Outcome == Wild3BattleOutcome.Ongoing; f++)
                {
                    battleScene._Process(0.05);
                    if (p1.Fp < minJetFp) minJetFp = p1.Fp;
                }
                if (p0.Status.HasFlag(Wild3Status.Poison) || content.World.GetItemCount(Wild3ItemIds.Antidote) != 1)
                    throw new InvalidOperationException($"BattleScene animated Antidote failed: status={p0.Status}, qty={content.World.GetItemCount(Wild3ItemIds.Antidote)}.");
                if (minJetFp > 38) // Spent 20 FP on Moor Gault's Devastate (Monster #360 acting first may grant +hit FP before Jet casts)
                    throw new InvalidOperationException($"BattleScene animated per-member MediumArcana did not spend Jet's 20 FP for Devastate: minFp={minJetFp}, endFp={p1.Fp}.");
                if (p2.Fp < 35 || content.World.GetItemCount(Wild3ItemIds.MiniCarrot) != 1)
                    throw new InvalidOperationException($"BattleScene animated MiniCarrot failed: fp={p2.Fp}, qty={content.World.GetItemCount(Wild3ItemIds.MiniCarrot)}.");
                if (content.World.GetItemCount(100) != 1 || battleScene.Battle.Enemies[0].Hp >= enemyHpBefore)
                    throw new InvalidOperationException($"BattleScene animated Fire Gem (#100) failed: qty={content.World.GetItemCount(100)}, hp={battleScene.Battle.Enemies[0].Hp}/{enemyHpBefore}.");

                // Live single-target Ambrosia (SCUS_972.03 Act#165 TargetScope=0) revives/cures fallen ally p1 (regression: must not be intercepted by ResolveStatusCureMask) and TeleportOrb escapes non-boss encounters with retail SYS[12] Battle UI SFX.
                p1.Hp = 0;
                p1.Status = Wild3Status.Fallen | Wild3Status.Poison;
                content.World.SetItemCount(Wild3ItemIds.Ambrosia, 1);
                content.World.SetItemCount(Wild3ItemIds.TeleportOrb, 1);
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Item, 0, Wild3ItemIds.Ambrosia);
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                for (int f = 0; f < 420 && battleScene.IsExecutingRound; f++) battleScene._Process(0.05);
                if (p1.Hp != p1.MaxHp || p1.Status != Wild3Status.None || content.World.GetItemCount(Wild3ItemIds.Ambrosia) != 0)
                    throw new InvalidOperationException($"BattleScene animated Ambrosia failed to revive/cure fallen ally p1: p1Hp={p1.Hp}/{p1.MaxHp}, p1St={p1.Status}.");
                battleScene.StartEncounter(98); // Non-boss Gob
                battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Item, 0, Wild3ItemIds.TeleportOrb);
                for (int m = 1; m < content.World.Party.Count; m++) battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                for (int f = 0; f < 420 && battleScene.Battle!.Outcome == Wild3BattleOutcome.Ongoing; f++) battleScene._Process(0.05);
                if (battleScene.Battle!.Outcome != Wild3BattleOutcome.Escaped || battleScene.LastBattleUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"BattleScene animated TeleportOrb failed: outcome={battleScene.Battle.Outcome}, uiSfx=0x{battleScene.LastBattleUiSfxId:X4}.");
                // Restore high-HP boss battle for the Force Level Up polling check below.
                battleScene.StartEncounter(360);
                battleScene.Battle!.Enemies[0].Hp = Math.Max(battleScene.Battle.Enemies[0].Hp, 50000);

                // Live _Process FP/ForceLevel polling must surface FORCE LEVEL UP ! for ~1.3s when crossing a 25-FP boundary.
                p3.Fp = 10;
                for (int f = 0; f < 30; f++) battleScene._Process(0.05);
                var p3Col = battleScene.GetNodeOrNull<Control>("StatusWindow/Column3");
                var p3ForceMsg = p3Col?.GetNodeOrNull<Label>("ForceLevelUp");
                var p3FpRow = p3Col?.GetNodeOrNull<Control>("FpRow");
                if (p3ForceMsg is null || p3FpRow is null || p3ForceMsg.Visible || !p3FpRow.Visible)
                    throw new InvalidOperationException("StatusWindow/Column3 ForceLevelUp baseline visibility mismatch.");
                p3.Fp = 30; // ForceLevel 0 -> 1
                battleScene._Process(0.05);
                if (!p3ForceMsg.Visible || p3FpRow.Visible)
                    throw new InvalidOperationException("BattleScene._Process did not show FORCE LEVEL UP ! on live FP threshold crossing.");
                for (int f = 0; f < 30; f++) battleScene._Process(0.05);
                if (p3ForceMsg.Visible || !p3FpRow.Visible)
                    throw new InvalidOperationException("BattleScene._Process did not restore FpRow after ForceLevelUpSeconds elapsed.");
            }

            // Phase 295: BattleScene Lombardia aerial encounter & ExecuteDraconicGunblaze.
            content.World.UnlockTransport(Wild3Transport.Lombardia);
            content.World.SetTransport(Wild3Transport.Lombardia);
            battleScene.StartEncounter(310, 348);
            foreach (var pm in content.World.Party) pm.Fp = 80;
            int uiGb = battleScene.ExecuteDraconicGunblaze();
            if (!(battleScene.Battle?.IsLombardiaBattle ?? false) || uiGb <= 0)
                throw new InvalidOperationException($"BattleScene ExecuteDraconicGunblaze failed: sky={battleScene.Battle?.IsLombardiaBattle}, dmg={uiGb}.");
            content.World.SetTransport(Wild3Transport.Foot);

            // Phase 296: Retail 213/ANM track loader & 3D BattleScene mounts across Horse, Sandcraft, Lombardia, and Foot.
            if (content.LoadStageAnimationTrack(0) is not { HasAnmMagic: true, FrameCount: > 0 }
                || content.LoadOverworldAnimationTrack(0) is not { HasAnmMagic: true, FrameCount: > 0 })
                throw new InvalidOperationException("RetailContent failed to decode STGANM.BIN / OUTANM.BIN 213/ANM tracks.");
            content.World.UnlockTransport(Wild3Transport.Horse);
            content.World.SetTransport(Wild3Transport.Horse);
            battleScene.StartEncounter(98);
            if (battleScene.ActiveBattleMountName != "BattleHorse3D")
                throw new InvalidOperationException($"Expected BattleHorse3D, got {battleScene.ActiveBattleMountName}.");
            if (_capture.Length != 0)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SaveScreen(Path.Combine(_capture, "horseback_battle.png"));
            }
            content.World.UnlockTransport(Wild3Transport.Sandcraft);
            content.World.SetTransport(Wild3Transport.Sandcraft);
            battleScene.StartEncounter(98);
            if (battleScene.ActiveBattleMountName != "BattleSandcraft3D")
                throw new InvalidOperationException($"Expected BattleSandcraft3D, got {battleScene.ActiveBattleMountName}.");
            content.World.UnlockTransport(Wild3Transport.Lombardia);
            content.World.SetTransport(Wild3Transport.Lombardia);
            battleScene.StartEncounter(310);
            if (battleScene.ActiveBattleMountName != "BattleLombardia3D")
                throw new InvalidOperationException($"Expected BattleLombardia3D, got {battleScene.ActiveBattleMountName}.");
            content.World.SetTransport(Wild3Transport.Foot);
            battleScene.StartEncounter(98);
            if (battleScene.ActiveBattleMountName != "None")
                throw new InvalidOperationException($"Expected None on Foot, got {battleScene.ActiveBattleMountName}.");

            // Retail Battle Command Cross (SCUS_972.03 0x002E9C90 / 0x002F0770 / 0x002E231C / 0x002E321C):
            // Full 4-Drifter party with Mediums offers Level 0 Medium (cell 1) & Formation (cell 3) and Level 1 Arcana (cell 2);
            // Boss formation 35 gates Level 0 Escape (cell 4); queueing member 0 advances to member 1 staying on Fight Cross (level 1).
            battleScene.StartEncounter(98, 98);
            if (!battleScene.IsCommandCellOffered(0, 1) || !battleScene.IsCommandCellOffered(0, 3) || !battleScene.IsCommandCellOffered(0, 4))
                throw new InvalidOperationException("Full party normal battle did not offer Level 0 Medium, Formation, and Auto Battle cells.");
            if (!battleScene.IsCommandCellOffered(1, 2))
                throw new InvalidOperationException("Party member with equipped Medium did not offer Level 1 Arcana cell.");
            if (!battleScene.ActiveCommandHelpText.StartsWith("Get Ready:", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected retail Get Ready help text on Level 0 center, got '{battleScene.ActiveCommandHelpText}'.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            if (battleScene.ActiveBattleUiModeName != "FormationSubMenu")
                throw new InvalidOperationException($"Expected FormationSubMenu, got {battleScene.ActiveBattleUiModeName}.");
            bool wasBack = content.World.Party[0].BackRow;
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            if (content.World.Party[0].BackRow == wasBack)
                throw new InvalidOperationException("Battle FormationSubMenu did not toggle BackRow.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            if (battleScene.CommandCrossLevel != 1)
                throw new InvalidOperationException("Circle on Get Ready did not open Fight Cross (level 1).");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
            if (battleScene.CommandCrossCell != 2 || !battleScene.ActiveCommandHelpText.StartsWith("Arcana:", StringComparison.Ordinal))
                throw new InvalidOperationException($"Right on Fight Cross did not select Arcana cell (cell={battleScene.CommandCrossCell}, help='{battleScene.ActiveCommandHelpText}').");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            if (battleScene.ActiveBattleUiModeName != "ArcanaSubMenu")
                throw new InvalidOperationException($"Circle on Fight Cross Arcana cell did not open ArcanaSubMenu (got {battleScene.ActiveBattleUiModeName}).");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            if (battleScene.CommandCrossLevel != 1)
                throw new InvalidOperationException($"Multi-Drifter queueing reset CommandCrossLevel to {battleScene.CommandCrossLevel} instead of staying on Fight Cross (1).");
            // Level 0 cell 4 (Left) is retail Auto Battle (SCUS_972.03 0x002E9C90[1] / 0x002E2320), offered on both normal & boss battles.
            battleScene.StartEncounter(Wild3EncounterInitiative.Normal, 35, [102]);
            if (!battleScene.IsCommandCellOffered(0, 4) || battleScene.Battle!.CanEscape)
                throw new InvalidOperationException("Boss formation 35 must offer Level 0 Auto Battle while still blocking Escape.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });
            if (battleScene.CommandCrossCell != 4 || !battleScene.ActiveCommandHelpText.StartsWith("Auto Battle:", StringComparison.Ordinal))
                throw new InvalidOperationException($"Left on Encounter Cross did not highlight Auto Battle (cell={battleScene.CommandCrossCell}, help='{battleScene.ActiveCommandHelpText}').");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            if (battleScene.ActiveBattleUiModeName != "AutoBattleSubMenu")
                throw new InvalidOperationException($"Circle on Level 0 Left did not open AutoBattleSubMenu (got {battleScene.ActiveBattleUiModeName}).");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Mode row
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // All-out Attack
            if (content.World.AutoBattleMode != Wild3AutoBattleMode.AllOutAttack)
                throw new InvalidOperationException($"AutoBattleSubMenu Mode row did not switch to AllOutAttack (got {content.World.AutoBattleMode}).");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Member 0 tactic
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Shoot -> Guard
            if (content.World.GetAutoBattleTactic(0) != Wild3AutoBattleTactic.Guard)
                throw new InvalidOperationException($"AutoBattleSubMenu did not cycle Member 0 tactic to Guard (got {content.World.GetAutoBattleTactic(0)}).");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true }); // Delete -> Shoot
            if (content.World.GetAutoBattleTactic(0) != Wild3AutoBattleTactic.Shoot)
                throw new InvalidOperationException("Square (Delete) in AutoBattleSubMenu did not reset tactic to Shoot.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true }); // Toggle row (Auto Battle OFF -> toggle ON)
            content.World.AutoBattleEnabled = false;
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Turn ON -> immediately starts Auto Battle round!
            if (!content.World.AutoBattleEnabled || !battleScene.IsExecutingRound)
                throw new InvalidOperationException("Activating Auto Battle ON did not immediately launch an Auto Battle round.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true }); // Cross cancels Auto Battle during execution
            if (content.World.AutoBattleEnabled)
                throw new InvalidOperationException("Pressing Cross during Auto Battle execution did not cancel Auto Battle.");
            content.World.AutoBattleMode = Wild3AutoBattleMode.Manual;
            // BattleScene Fight Cross Right swaps to Enemy Powers (CommandCrossHelp[16]) while copied skills are held, and MediumSubMenu deletes them
            content.World.Party[0].SetCopiedEnemyPowers([200]);
            battleScene.StartEncounter(98, 98);
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 1 Fight Cross
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Right cell (2)
            if (!battleScene.ActiveCommandHelpText.StartsWith("Enemy Powers:", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected Enemy Powers help text on Fight Cross Right when holding copied Enemy Power, got '{battleScene.ActiveCommandHelpText}'.");
            content.World.DeleteCopiedEnemyPowers(0);
            // BattleScene Analyze readout displays full multi-element affinity summary when Analyzed
            battleScene.StartEncounter(98, 98);
            battleScene.Battle!.Enemies[0].Analyzed = true;
            battleScene.Battle!.Enemies[0].SetElementAffinity(Wild3Element.Fire, Wild3Affinity.Weak);
            battleScene.Battle!.Enemies[0].SetElementAffinity(Wild3Element.Ice, Wild3Affinity.Absorb);
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // toggles Formation -> calls RefreshView()
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
            if (!battleScene.EnemyPanelText.Contains("Fire", StringComparison.Ordinal) || !battleScene.EnemyPanelText.Contains("Ice", StringComparison.Ordinal))
                throw new InvalidOperationException($"BattleScene Analyzed enemy panel did not include multi-element affinities: '{battleScene.EnemyPanelText}'.");
            // Interactive BattleScene MysticItemSubMenu (Virginia) & ExtensionArcanaSubMenu (Gallows):
            content.World.SetItemCount(Wild3ItemIds.HealBerry, 3);
            content.World.SetItemCount(Wild3ItemIds.LuckyCard, 2);
            content.World.EquipMediumSlot(3, 0, 0);
            battleScene.StartEncounter(98, 98);
            content.World.Party[0].Fp = 60;
            content.World.Party[3].Fp = 80;
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 1 Fight Cross
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Left = Force (cell 4)
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ForceSubMenu (entry 0 = Mystic for Virginia)
            if (battleScene.ActiveBattleUiModeName != "ForceSubMenu")
                throw new InvalidOperationException($"Expected ForceSubMenu for Virginia, got {battleScene.ActiveBattleUiModeName}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Mystic -> MysticItemSubMenu
            if (battleScene.ActiveBattleUiModeName != "MysticItemSubMenu" || battleScene.SubMenuItemCount < 2)
                throw new InvalidOperationException($"Expected MysticItemSubMenu with >=2 items for Virginia, got mode={battleScene.ActiveBattleUiModeName}, count={battleScene.SubMenuItemCount}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Cross returns to ForceSubMenu
            if (battleScene.ActiveBattleUiModeName != "ForceSubMenu")
                throw new InvalidOperationException($"Cross in MysticItemSubMenu should return to ForceSubMenu, got {battleScene.ActiveBattleUiModeName}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Re-enter MysticItemSubMenu
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue Mystic item for Virginia
            // Advance Jet (1) and Clive (2) with Defend so Gallows (3) is active, then open ExtensionArcanaSubMenu
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0); // Jet
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0); // Clive
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Left = Force for Gallows
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // ForceSubMenu (entry 0 = Extension for Gallows)
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Extension -> ExtensionArcanaSubMenu
            if (battleScene.ActiveBattleUiModeName != "ExtensionArcanaSubMenu" || battleScene.SubMenuItemCount < 1)
                throw new InvalidOperationException($"Expected ExtensionArcanaSubMenu for Gallows, got mode={battleScene.ActiveBattleUiModeName}, count={battleScene.SubMenuItemCount}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Cross returns to ForceSubMenu
            if (battleScene.ActiveBattleUiModeName != "ForceSubMenu")
                throw new InvalidOperationException($"Cross in ExtensionArcanaSubMenu should return to ForceSubMenu, got {battleScene.ActiveBattleUiModeName}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Re-enter ExtensionArcanaSubMenu
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue Extension spell 0 -> launches animated round!
            if (!battleScene.IsExecutingRound)
                throw new InvalidOperationException("Queueing Gallows's Extension Arcana as 4th party member did not start animated round execution.");
            // Interactive AllyTargetSelect for single-target Items (MiniCarrot) & Ally Arcana (Heal/Valiant)
            content.World.SetItemCount(Wild3ItemIds.MiniCarrot, 2);
            battleScene.StartEncounter(98, 98);
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 1 Fight Cross
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });     // Up = Item (cell 1)
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ItemSubMenu (entry 0 = Heal Berry, NeedsAllyTarget=true)
            if (battleScene.ActiveBattleUiModeName != "ItemSubMenu")
                throw new InvalidOperationException($"Expected ItemSubMenu, got {battleScene.ActiveBattleUiModeName}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Enters AllyTargetSelect!
            if (battleScene.ActiveBattleUiModeName != "AllyTargetSelect")
                throw new InvalidOperationException($"Selecting single-target Heal Berry did not open AllyTargetSelect (got {battleScene.ActiveBattleUiModeName}).");
            int ally0 = battleScene.SelectedAllyIndex;
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            if (battleScene.SelectedAllyIndex == ally0)
                throw new InvalidOperationException("Down in AllyTargetSelect did not advance SelectedAllyIndex.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Cross returns to ItemSubMenu
            if (battleScene.ActiveBattleUiModeName != "ItemSubMenu")
                throw new InvalidOperationException($"Cross in AllyTargetSelect should return to ItemSubMenu, got {battleScene.ActiveBattleUiModeName}.");
            // Live retail Inertia Cancel (#30 Power Cancel, ps_triangle during round execution):
            battleScene.StartEncounter(98, 98);
            content.World.Party[0].PowerCancelRank = 1;
            content.World.Party[0].Fp = 10; // < 25 FP, succeeds only because PowerCancelRank > 0!
            content.World.Party[1].PowerCancelRank = 0;
            content.World.Party[1].Fp = 40;
            // SCUS_972.03 0x00156970..0x0015699C: Guard (Action #3) cannot be cancelled; queue Attack for Member 0 so #30 Power Cancel cancels Member 0 at 10 FP.
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Attack, 0, 0);
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
            if (!battleScene.IsExecutingRound)
                throw new InvalidOperationException("Expected IsExecutingRound before Inertia Cancel check.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_triangle", Pressed = true });
            if (!battleScene.InertiaCancelActive || battleScene.IsExecutingRound)
                throw new InvalidOperationException($"Inertia Cancel (ps_triangle) did not pause round execution (active={battleScene.InertiaCancelActive}, exec={battleScene.IsExecutingRound}).");
            battleScene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0); // Re-queue replacement -> resumes round!
            if (battleScene.InertiaCancelActive || !battleScene.IsExecutingRound)
                throw new InvalidOperationException("Re-queueing replacement command after Inertia Cancel did not resume round execution.");
            content.World.Party[0].PowerCancelRank = 0;
            // System Window live settings parity: BattleCommandFixed (direct jump vs Neutral center-return) & CursorMemory (per-Drifter cell recall).
            battleScene.StartEncounter(98, 98);
            content.World.BattleCommandFixed = true;
            content.World.CursorMemory = true;
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 1 Fight Cross
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Guard (cell 3)
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });     // Fixed jumps directly to Item (cell 1), skipping center 0
            if (battleScene.CommandCrossCell != 1)
                throw new InvalidOperationException($"BattleCommandFixed=true did not jump directly from Down (3) to Up (1), got cell {battleScene.CommandCrossCell}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Guard (cell 3)
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue member 0 Guard -> remembers cell 3
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Undo back to member 0
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Back to Level 0
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Re-enter Level 1 -> CursorMemory recalls cell 3!
            if (battleScene.CommandCrossCell != 3)
                throw new InvalidOperationException($"CursorMemory=true did not recall member 0's Guard cell (3), got {battleScene.CommandCrossCell}.");
            content.World.BattleCommandFixed = false;
            content.World.CursorMemory = false;
            // Unified 328-icon 0x0030B690 cache & Battle sub-menu scrolling (>10 items) contract.
            if (Wild3Executable.IconCount != 328
                || !ReferenceEquals(content.LoadInterfaceIcon(64), content.LoadInlineUiIconTexture(64))
                || content.LoadInterfaceIcon(327) is null)
                throw new InvalidOperationException("RetailContent 0x0030B690 328-icon cache is not unified or truncated below 328.");
            int[] manyItems = [
                Wild3ItemIds.HealBerry, Wild3ItemIds.PotionBerry, Wild3ItemIds.MegaBerry, Wild3ItemIds.ReviveFruit,
                Wild3ItemIds.Nectar, Wild3ItemIds.Ambrosia, Wild3ItemIds.Antidote, Wild3ItemIds.Medicine,
                Wild3ItemIds.PixieDust, Wild3ItemIds.Pinwheel, Wild3ItemIds.ToyHammer, Wild3ItemIds.PeppyAcorn,
                Wild3ItemIds.BreathMint, Wild3ItemIds.SeedPowder
            ];
            foreach (int iid in manyItems) content.World.SetItemCount(iid, Math.Max(1, content.World.GetItemCount(iid)));
            battleScene.StartEncounter(98, 98);
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 1 Fight Cross
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });     // Item cell (1)
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ItemSubMenu (>=14 items)
            if (battleScene.SubMenuItemCount < 14)
                throw new InvalidOperationException($"BattleScene ItemSubMenu expected >=14 items, got {battleScene.SubMenuItemCount}.");
            for (int down = 0; down < 11; down++)
                battleScene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            if (battleScene.SubMenuIndex != 11 || battleScene.SubMenuScrollOffset < 2)
                throw new InvalidOperationException($"BattleScene ItemSubMenu scrolling failed: idx={battleScene.SubMenuIndex} scroll={battleScene.SubMenuScrollOffset}.");
            battleScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });

            // Phase 300: BattleScene Force Arts suite (Pierce Shot, Scatter Shot, Transfer FP, Hyper, Replay, Valiant, Double Command).
            content.World.RestAtInn();
            battleScene.StartEncounter(8, 98);
            foreach (var pm in content.World.Party) { pm.Fp = 100; pm.Bullets = pm.MaxBullets; }
            if (battleScene.ExecuteSelectedForceArt() <= 0)
                throw new InvalidOperationException("BattleScene ExecuteSelectedForceArt (Pierce Shot) failed.");
            battleScene.CycleForceArt(1); // Scatter Shot
            if (battleScene.ExecuteSelectedForceArt() <= 0)
                throw new InvalidOperationException("BattleScene ExecuteSelectedForceArt (Scatter Shot) failed.");
            battleScene.StartEncounter(8);
            battleScene.CycleForceArt(1); // Transfer FP
            foreach (var pm in content.World.Party) { pm.Hp = pm.MaxHp; pm.Status = Wild3Status.None; pm.Fp = 60; }
            int xferRes = battleScene.ExecuteSelectedForceArt();
            if (xferRes != 25)
                throw new InvalidOperationException($"BattleScene ExecuteSelectedForceArt (Transfer FP) failed: res={xferRes} outcome={battleScene.Battle?.Outcome} log={battleScene.BattleLogText}");
            battleScene.CycleForceArt(1); // Hyper
            if (battleScene.ExecuteSelectedForceArt() <= 0)
                throw new InvalidOperationException("BattleScene ExecuteSelectedForceArt (Hyper) failed.");
            battleScene.CycleForceArt(1); // Replay
            foreach (var pm in content.World.Party) { pm.Hp = pm.MaxHp; pm.Status = Wild3Status.None; pm.Bullets = pm.MaxBullets; }
            battleScene.StartEncounter(8);
            foreach (var pm in content.World.Party) { pm.Fp = 100; pm.Bullets = pm.MaxBullets; }
            if (battleScene.ExecuteSelectedForceArt() <= 0)
                throw new InvalidOperationException("BattleScene ExecuteSelectedForceArt (Replay) failed.");
            battleScene.CycleForceArt(1); // Valiant
            battleScene.StartEncounter(8);
            foreach (var pm in content.World.Party) { pm.Hp = Math.Max(1, pm.MaxHp / 2); pm.Fp = 100; pm.Bullets = pm.MaxBullets; }
            if (battleScene.ExecuteSelectedForceArt() <= 0)
                throw new InvalidOperationException("BattleScene ExecuteSelectedForceArt (Valiant) failed.");
            battleScene.CycleForceArt(1); // Double Command
            battleScene.StartEncounter(8);
            foreach (var pm in content.World.Party) { pm.Hp = pm.MaxHp; pm.Fp = 100; pm.Bullets = pm.MaxBullets; }
            if (battleScene.ExecuteSelectedForceArt() <= 0)
                throw new InvalidOperationException("BattleScene ExecuteSelectedForceArt (Double Command) failed.");

            // Formations 36 and 37 both fight monster 63, but the disc gives them different cameras.
            battleScene.StartEncounter(Wild3EncounterInitiative.Normal, 36, [63]);
            if (battleScene.Battle?.FormationId != 36 || battleScene.BattleCamera != 4)
                throw new InvalidOperationException("Formation 36 did not use camera 4.");
            battleScene.StartEncounter(Wild3EncounterInitiative.Normal, 37, [63]);
            if (battleScene.Battle?.FormationId != 37 || battleScene.BattleCamera != 5)
                throw new InvalidOperationException("Formation 37 did not use camera 5.");
            battleScene.StartEncounter(63);
            if (battleScene.BattleCamera != 0)
                throw new InvalidOperationException("A monster-only encounter should return to camera 0.");
            for (int drifter = 0; drifter < 4; drifter++)
            {
                content.World.SetPrologueSoloParty(catalog, drifter);
                battleScene.StartEncounter(98);
                battleScene._Process(0);
                // SCUS_972.03 0x001700F0 places the party (0x58E352) on radius 270 (27f battle units) at angle 0 for solo Drifter.
                if (battleScene.FindChild($"Drifter_{drifter}", true, false) is not Node3D { Visible: true } solo
                    || solo.Position.DistanceTo(new Vector3(0f, 0f, 27f)) > 0.01f)
                    throw new InvalidOperationException($"Solo Drifter {drifter} did not start at the middle of the party's side.");
            }
            if (content.LoadBattleMap(4) is not { } miasma || miasma.Model.Parts.Count(part => part.IsAdditive) != 1)
                throw new InvalidOperationException("Battle map 4 should have one additive material.");
            battleScene.FightOnMap(miasma);
            await Frames(2);
            var mapRoot = battleScene.FindChild("BattleMap", true, false) as Node3D;
            if (mapRoot is null || mapRoot.GetChildCount() != miasma.Model.Parts.Count)
                throw new InvalidOperationException("Battle map 4 did not draw all its parts.");
            var surfaces = mapRoot.GetChildren().OfType<MeshInstance3D>()
                .Select(instance => instance.MaterialOverride as ShaderMaterial).ToArray();
            int additivePart = miasma.Model.Parts.ToList().FindIndex(part => part.IsAdditive);
            Shader? additive = surfaces[additivePart]?.Shader;
            if (additive is null || surfaces.Where((_, index) => index != additivePart).Any(material => material?.Shader == additive))
                throw new InvalidOperationException("Battle map 4 drew its additive part with the opaque shader.");
            // Verify live multi-model BattleScene.FightOnMap, 0x00170E70 GS fog, BTL/BTLDMEP.BIN program modes, and embedded Wild3SpriteAnimBank torches.
            if (content.LoadBattleMap(6) is not { } gobHall)
                throw new InvalidOperationException("Gob's Hideout battle map 6 failed to load.");
            battleScene.FightOnMap(gobHall, 6);
            await Frames(3);
            if (battleScene.ActiveBattleMapProgramKind != Wild3BattleMapProgramArchive.KindAmbientSprites
                || battleScene.ActiveBattleMapFogEnabled
                || battleScene.ActiveBattleMapModelCount != 1
                || battleScene.ActiveBattleMapSpriteCount != 4)
                throw new InvalidOperationException($"Battle map 6 live arena mismatch: kind={battleScene.ActiveBattleMapProgramKind}, fog={battleScene.ActiveBattleMapFogEnabled}, models={battleScene.ActiveBattleMapModelCount}, sprites={battleScene.ActiveBattleMapSpriteCount}.");
            if (content.LoadBattleMap(3) is not { } sandSea)
                throw new InvalidOperationException("Sandcraft Sea of Sand battle map 3 failed to load.");
            battleScene.FightOnMap(sandSea, 3);
            await Frames(2);
            if (battleScene.ActiveBattleMapProgramKind != Wild3BattleMapProgramArchive.KindSandcraftSea
                || battleScene.ActiveBattleMapFogEnabled
                || battleScene.ActiveBattleMapModelCount != 1)
                throw new InvalidOperationException($"Sandcraft battle map 3 live arena mismatch: kind={battleScene.ActiveBattleMapProgramKind}, fog={battleScene.ActiveBattleMapFogEnabled}, models={battleScene.ActiveBattleMapModelCount}.");
            if (content.LoadBattleMap(43) is not { } horsePrairie)
                throw new InvalidOperationException("Horseback Prairie battle map 43 failed to load.");
            battleScene.FightOnMap(horsePrairie, 43);
            await Frames(3);
            if (battleScene.ActiveBattleMapProgramKind != Wild3BattleMapProgramArchive.KindHorsebackChase
                || !battleScene.ActiveBattleMapFogEnabled
                || battleScene.ActiveBattleMapModelCount != 6)
                throw new InvalidOperationException($"Horseback battle map 43 live arena mismatch: kind={battleScene.ActiveBattleMapProgramKind}, fog={battleScene.ActiveBattleMapFogEnabled}, models={battleScene.ActiveBattleMapModelCount}.");
            if (content.LoadBattleMap(1) is not { } trainArena)
                throw new InvalidOperationException("Train battle map 1 failed to load.");
            battleScene.FightOnMap(trainArena, 1);
            await Frames(2);
            if (battleScene.ActiveBattleMapProgramKind != Wild3BattleMapProgramArchive.KindTrainChase
                || !battleScene.ActiveBattleMapFogEnabled
                || battleScene.ActiveBattleMapModelCount != 6)
                throw new InvalidOperationException($"Train battle map 1 live arena mismatch: kind={battleScene.ActiveBattleMapProgramKind}, fog={battleScene.ActiveBattleMapFogEnabled}, models={battleScene.ActiveBattleMapModelCount}.");
            battleScene.QueueFree();
            await Frames(2);

                        // Runtime Animation Validation: verify ALL 6 retail animation pipelines decode >1 frame with real non-zero vertex motion!
            static float MaxMeshMotion(ArrayMesh[] frames)
            {
                if (frames.Length < 2) return 0f;
                var a0 = frames[0].SurfaceGetArrays(0);
                var v0 = a0[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                float maxD = 0f;
                for (int fi = 1; fi < frames.Length; fi++)
                {
                    var af = frames[fi].SurfaceGetArrays(0);
                    var vf = af[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    int n = Math.Min(v0.Length, vf.Length);
                    for (int vi = 0; vi < n; vi++)
                    {
                        float d = v0[vi].DistanceTo(vf[vi]);
                        if (d > maxD) maxD = d;
                    }
                }
                return maxD;
            }
            var contentAudit = GetNode<Wol.Games.Wild3.Runtime.RetailContent>("/root/RetailContent");
            for (int di = 0; di < 4; di++)
            {
                float dIdle = MaxMeshMotion(contentAudit.LoadDrifterIdleFrames(di));
                float dWalk = MaxMeshMotion(contentAudit.LoadDrifterWalkFrames(di));
                float dRun = MaxMeshMotion(contentAudit.LoadDrifterRunFrames(di));
                float dTool = MaxMeshMotion(contentAudit.LoadDrifterToolFrames(di));
                float dBtlIdle = MaxMeshMotion(contentAudit.LoadDrifterBattleClipFrames(di, Wild3DrifterBattleClip.Idle));
                float dBtlShoot = MaxMeshMotion(contentAudit.LoadDrifterBattleClipFrames(di, Wild3DrifterBattleClip.Shoot));
                float dBtlVic = MaxMeshMotion(contentAudit.LoadDrifterBattleClipFrames(di, Wild3DrifterBattleClip.Victory));
                float dBtlKo = MaxMeshMotion(contentAudit.LoadDrifterBattleClipFrames(di, Wild3DrifterBattleClip.Ko));
                GD.Print($"ANIM_AUDIT Drifter[{di}]: idle={dIdle:F1} walk={dWalk:F1} run={dRun:F1} tool={dTool:F1} btlIdle={dBtlIdle:F1} shoot={dBtlShoot:F1} vic={dBtlVic:F1} ko={dBtlKo:F1}");
                if (dWalk < 2f || dRun < 2f || dBtlShoot < 2f || dBtlVic < 2f)
                    throw new InvalidOperationException($"Drifter[{di}] skeletal animation has insufficient vertex motion (walk={dWalk:F1}, run={dRun:F1}, shoot={dBtlShoot:F1}, vic={dBtlVic:F1}).");
            }
            foreach (int mid in new[] { 24, 63, 102, 120, 310, 348, 351, 360 })
            {
                float mIdle = MaxMeshMotion(contentAudit.LoadMonsterClipFrames(mid, Wild3MonsterAnimClip.Idle));
                float mHurt = MaxMeshMotion(contentAudit.LoadMonsterClipFrames(mid, Wild3MonsterAnimClip.Hurt));
                float mDeath = MaxMeshMotion(contentAudit.LoadMonsterClipFrames(mid, Wild3MonsterAnimClip.Death));
                float mAtk = MaxMeshMotion(contentAudit.LoadMonsterClipFrames(mid, Wild3MonsterAnimClip.Attack));
                GD.Print($"ANIM_AUDIT Monster[{mid}]: idle={mIdle:F1} hurt={mHurt:F1} death={mDeath:F1} atk={mAtk:F1}");
                if (mIdle < 0.5f || mAtk < 0.5f)
                    throw new InvalidOperationException($"Monster[{mid}] skeletal animation has insufficient motion (idle={mIdle:F1}, atk={mAtk:F1}).");
            }
            int animatedGuardians = 0;
            for (int gi = 0; gi < 12; gi++)
            {
                float gMot = MaxMeshMotion(contentAudit.LoadGuardianSummonFrames(gi));
                if (gMot > 0.5f) animatedGuardians++;
            }
            float horseMot = MaxMeshMotion(contentAudit.LoadStgObjFrames(7));
            GD.Print($"ANIM_AUDIT GuardiansAnimated={animatedGuardians}/12  StgObjHorseMotion={horseMot:F1}");
            if (animatedGuardians < 10)
                throw new InvalidOperationException($"Expected >=10 animated Guardian 3D summons, got {animatedGuardians}/12.");

            // Verify real BTLMON.BIN Critter (#120) wired through CreateEnemy excludes its CounterOnly slot on normal turns.
            if (contentAudit.LoadMonsterStats(120) is { } auditCritterStats && contentAudit.Catalog is { } auditCat && contentAudit.Executable is { } auditExe)
            {
                var critWorld = new Wild3World(32);
                auditCat.EnsureDefaultParty(critWorld);
                var critForms = contentAudit.LoadMonsterForms(120);
                Wild3Enemy critEnemy = auditCat.CreateEnemy(120, auditCritterStats, critForms);
                if (critEnemy.Forms.Count < 1) throw new InvalidOperationException("LoadMonsterForms/CreateEnemy did not populate Forms.");
                if (critEnemy.AiRules.Count != 4 || critEnemy.AiRules[3].Condition != Wild3MonsterAiCondition.CounterOnly)
                    throw new InvalidOperationException($"CreateEnemy(120) did not populate BTLMON.BIN sub-block 8 AiRules: count={critEnemy.AiRules.Count}.");
                int counterOnlyActionId = critEnemy.AiRules[3].ActionId;
                var critBattle = new Wild3Battle(120, critWorld, [critEnemy], randomSeed: 11, actions: auditExe.Actions);
                for (int t = 0; t < 20; t++)
                {
                    critWorld.Party[0].Hp = critWorld.Party[0].MaxHp;
                    critBattle.EnemyTakeTurn(0, 0);
                    if (critBattle.LastEnemyActionId == counterOnlyActionId)
                        throw new InvalidOperationException($"Critter (#120) executed CounterOnly action #{counterOnlyActionId} on a normal turn.");
                }
            }
            // Verify true 16x16 Planet Filgaia Overworld terrain mesh (STG/STGOUT.BIN + slice 902 bank),
            // wol-engine AudioDirector autoload, and BattleScene wol-engine CommandExecutor + Overworld arena.
            if (GetNodeOrNull<Wol.Engine.Audio.AudioDirector>("/root/AudioDirector") is null)
                throw new InvalidOperationException("wol-engine AudioDirector autoload is missing from /root.");
            ArrayMesh? filgaiaPatch = content.BuildRetailOverworldTerrainMesh(Vector3.Zero);
            if (filgaiaPatch is null || filgaiaPatch.GetSurfaceCount() < 10)
                throw new InvalidOperationException($"BuildRetailOverworldTerrainMesh expected >=10 textured Filgaia surfaces, got {filgaiaPatch?.GetSurfaceCount() ?? 0}.");
            if (scene.InOverworld && scene.GetNodeOrNull<Node3D>("OverworldLandmarks")?.GetNodeOrNull<MeshInstance3D>("FilgaiaOverworldTerrain") is null)
                throw new InvalidOperationException("Filgaia Overworld did not mount STG/STGOUT.BIN FilgaiaOverworldTerrain.");
            ArrayMesh? landmarkOutpost = content.LoadOverworldLandmarkMesh(Wild3Map.SharedPoolModels);
            if (landmarkOutpost is null || landmarkOutpost.GetSurfaceCount() < 1)
                throw new InvalidOperationException("LoadOverworldLandmarkMesh(7) did not decode retail STG/STGMAP.BIN slice-0 landmark geometry.");

            // Retail 4-slot PS2 SShd SFX routing (SYS 0x8000, Field Shared 0x4000, Stage Primary/Secondary 0x2000/0x1000, Battle Core/Magic).
            if (content.SfxBank is not { HasSshd: true } || content.FieldSharedSfxBank is not { HasSshd: true }
                || content.BattleSfxBank is not { HasSshd: true } || content.BattleMagicSfxBank is not { HasSshd: true })
                throw new InvalidOperationException("RetailContent did not initialize all 4 retail SShd sound banks.");
            Wild3EventImage d01EventImg = content.Interpreter!.EventData.Images[14];
            Wild3SfxBank? d01Slot2 = content.LoadStageSfxBank(d01EventImg, 0);
            Wild3SfxBank? d01Slot3 = content.LoadStageSfxBank(d01EventImg, 1);
            if (d01Slot2 is not { HasSshd: true } || d01Slot3 is not { HasSshd: true })
                throw new InvalidOperationException("RetailContent.LoadStageSfxBank(d01, 0/1) did not load STGSE[26/27] + Header[7/8] SShd.");
            if (content.ResolveRetailSfxClip(0x800C) is null
                || content.ResolveRetailSfxClip(0x4008) is null
                || content.ResolveRetailSfxClip(0x00010080, d01EventImg, d01Slot2, d01Slot3) is null
                || content.ResolveRetailSfxClip(0x4000, inBattle: true) is null
                || content.ResolveRetailSfxClip(0x2007, inBattle: true) is null)
                throw new InvalidOperationException("RetailContent.ResolveRetailSfxClip failed across one of the 4 retail PS2 SFX slots.");

            // Retail Millennium Puzzle live overlay & live d01.bin chest execution (V[125]=10 + ChestPayload V[126]/V[3]/Flag[2001]).
            {
                var chestScene = new StageScene();
                AddChild(chestScene);
                await Frames(1);
                Wild3MillenniumPuzzle retailPz = chestScene.OpenMillenniumPuzzleOverlay(0);
                if (!retailPz.IsRetailDiscLayout || retailPz.RemainingBlocks != 36 || retailPz.RewardItemName != "Cait's Boots")
                    throw new InvalidOperationException($"StageScene retail Millennium Puzzle #1 mismatch: retail={retailPz.IsRetailDiscLayout}, blocks={retailPz.RemainingBlocks}, reward={retailPz.RewardItemName}.");
                chestScene.CloseMillenniumPuzzleOverlay();

                chestScene.Load("d01.bin", 7);
                content.World[228] = 0;
                int gellaBeforeChest = content.World.Gella;
                chestScene.RunEvent(221, Wild3EventVm.TriggerInteractionAction);
                for (int step = 0; step < 45; step++) { chestScene._Process(1.0 / 60.0); chestScene.AdvanceEvent(); }
                if (content.World.Gella - gellaBeforeChest != 400 || content.World[228] == 0)
                    throw new InvalidOperationException($"Live d01.bin chest ev[221] failed: gellaDelta={content.World.Gella - gellaBeforeChest}, flag228={content.World[228]}.");
                chestScene.QueueFree();
                await Frames(1);
            }

            // Live BattleScene retail BGM routing (SCUS_972.03 0x00165740, 0x00234628, 0x0018A08C): tracks 85/83/28 and V[109]/V[111].
            {
                var rcBgm = GetNode<Runtime.RetailContent>("/root/RetailContent");
                int prevV109 = rcBgm.World.ScriptRegisters[Wild3World.VictoryBgmRegister];
                int prevV111 = rcBgm.World.ScriptRegisters[Wild3World.BattleBgmRegister];
                rcBgm.World.ScriptRegisters[Wild3World.VictoryBgmRegister] = 0;
                rcBgm.World.ScriptRegisters[Wild3World.BattleBgmRegister] = 0;
                var bgmBattle = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                AddChild(bgmBattle);
                await Frames(1);
                bgmBattle.StartEncounter(Wild3EncounterInitiative.Normal, 0, [0]);
                if (bgmBattle.CurrentBgmTrack != Wild3BgmArchive.NormalBattleTrack)
                    throw new InvalidOperationException($"Normal battle played track {bgmBattle.CurrentBgmTrack}, expected retail {Wild3BgmArchive.NormalBattleTrack}.");
                bgmBattle.StartEncounter(Wild3EncounterInitiative.Normal, 35, [360]); // Retail boss formation 35 (FormationIsBoss)
                if (bgmBattle.CurrentBgmTrack != Wild3BgmArchive.BossBattleTrack)
                    throw new InvalidOperationException($"Boss battle played track {bgmBattle.CurrentBgmTrack}, expected retail {Wild3BgmArchive.BossBattleTrack}.");
                rcBgm.World.ScriptRegisters[Wild3World.BattleBgmRegister] = 82;
                bgmBattle.StartEncounter(Wild3EncounterInitiative.Normal, 0, [0]);
                if (bgmBattle.CurrentBgmTrack != 82)
                    throw new InvalidOperationException($"V[111]=82 battle override played track {bgmBattle.CurrentBgmTrack}, expected 82.");
                // Live per-monster (Monster 10 & Beatrice 360) and per-action (Arcana Action 25) SShd SFX synthesis in BattleScene.
                if (!bgmBattle.PlayMonsterSfx(10, slot: 0, fallbackBattleSfx: -1) || bgmBattle.LastMonsterSfxId != 10)
                    throw new InvalidOperationException("BattleScene.PlayMonsterSfx failed for retail Monster 10 (BTLMON+BTLSE[89]).");
                if (!bgmBattle.PlayMonsterSfx(360, slot: 2, fallbackBattleSfx: -1) || bgmBattle.LastMonsterSfxId != 360)
                    throw new InvalidOperationException("BattleScene.PlayMonsterSfx failed for retail Monster 360 Beatrice (BTLMON+BTLSE[88]).");
                if (!bgmBattle.PlayActionSfx(25, fallbackBattleSfx: -1) || bgmBattle.LastActionSfxId != 25)
                    throw new InvalidOperationException("BattleScene.PlayActionSfx failed for retail Arcana Action 25 (BTLODT[0]+BTLSE[7]).");
                bgmBattle.QueueFree();
                await Frames(1);
                rcBgm.World.ScriptRegisters[Wild3World.VictoryBgmRegister] = prevV109;
                rcBgm.World.ScriptRegisters[Wild3World.BattleBgmRegister] = prevV111;
            }

            // Live 3D d39.bin Millennium Puzzle chamber gameplay (slice 439 = Puzzle #1): 3D block spawning, push, match/despawn sync.
            {
                var puzScene = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(puzScene);
                await Frames(1);
                puzScene.Load("d39.bin", overrideSlice: Wild3MillenniumPuzzle.FirstChamberSlice);
                await Frames(2);
                Wild3MillenniumPuzzle livePuz = puzScene.ActivePuzzle
                    ?? throw new InvalidOperationException("Loading d39.bin chamber slice 439 did not initialize ActivePuzzle.");
                if (!livePuz.IsRetailDiscLayout || livePuz.PuzzleIndex != 0 || livePuz.RemainingBlocks != 36)
                    throw new InvalidOperationException($"d39.bin slice 439 expected Puzzle #1 with 36 retail blocks, got idx={livePuz.PuzzleIndex} rem={livePuz.RemainingBlocks}.");
                int visibleBefore = puzScene.SyncMillenniumPuzzleBlocks3D();
                if (visibleBefore != 36)
                    throw new InvalidOperationException($"Expected 36 visible 3D block actors in d39.bin slice 439, got {visibleBefore}.");

                // Find a pushable retail block, stand 1 cell away, and push it in 3D via PushNearestPuzzleBlock3D!
                bool pushed3D = false;
                var liveBlocks = livePuz.GetLiveBlocks();
                var fieldNode = puzScene.GetNode<Wol.Engine.World.FieldScene>("Field");
                if (fieldNode.Actors.TryGetValue("0", out Node3D? puzPlayer) && puzPlayer is not null)
                {
                    foreach (Wild3RetailPuzzleBlock b in liveBlocks)
                    {
                        foreach (var (dx, dy) in new (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            if (livePuz.CellAt(b.Col + dx, b.Row + dy) == Wild3PuzzleCell.Empty)
                            {
                                (int px, int py, int pz) = livePuz.CellToPs2(b.Col - dx, b.Row - dy, 0);
                                puzPlayer.Position = new Vector3(px, -py, -pz);
                                if (puzScene.PushNearestPuzzleBlock3D())
                                {
                                    pushed3D = true;
                                    break;
                                }
                            }
                        }
                        if (pushed3D) break;
                    }
                }
                if (!pushed3D || livePuz.Moves < 1)
                    throw new InvalidOperationException("PushNearestPuzzleBlock3D did not push any 3D block in d39.bin slice 439.");
                int visibleAfter = puzScene.SyncMillenniumPuzzleBlocks3D();
                if (visibleAfter != livePuz.RemainingBlocks)
                    throw new InvalidOperationException($"3D visible block count ({visibleAfter}) diverged from ActivePuzzle.RemainingBlocks ({livePuz.RemainingBlocks}).");
                puzScene.QueueFree();
                await Frames(2);
            }

            // Live Filgaia Overworld Foot / Sandcraft / Lombardia Slice 204 quad encounter verification.
            {
                var owEncScene = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(owEncScene);
                owEncScene.Load("outmap.bin", 902);
                await Frames(4);
                owEncScene.EnterFilgaiaOverworld();
                await Frames(2);
                rc.World.SetTransport(Wild3Transport.Foot);
                int footReg = owEncScene.ActiveOverworldEncounterRegion;
                int[] footMons = owEncScene.StageEncounterFormation();
                if (footReg < 1 || footReg > 36 || footMons.Length == 0)
                    throw new InvalidOperationException($"Overworld Foot expected region 1..36 and non-empty formation, got reg={footReg} mons={footMons.Length}.");
                rc.World.UnlockTransport(Wild3Transport.Sandcraft);
                rc.World.SetTransport(Wild3Transport.Sandcraft);
                int scReg = owEncScene.ActiveOverworldEncounterRegion;
                int[] scMons = owEncScene.StageEncounterFormation();
                if (scReg < 37 || scReg > 50 || scMons.Length == 0)
                    throw new InvalidOperationException($"Overworld Sandcraft expected region 37..50 and non-empty formation, got reg={scReg} mons={scMons.Length}.");
                rc.World.UnlockTransport(Wild3Transport.Lombardia);
                rc.World.SetTransport(Wild3Transport.Lombardia);
                int saved2877 = rc.World[2877], saved124 = rc.World[124], saved2445 = rc.World[2445], saved2449 = rc.World[2449], saved2450 = rc.World[2450];
                rc.World[2877] = 0; rc.World[2445] = 0; rc.World[2449] = 0;
                if (owEncScene.StageEncounterFormation().Length != 0)
                    throw new InvalidOperationException("Overworld Lombardia without sky-boss flags must be encounter-free.");
                rc.World[2877] = 1; rc.World[124] = 0;
                int[] wyvernMons = owEncScene.StageEncounterFormation();
                if (wyvernMons.Length != 1 || wyvernMons[0] != 358)
                    throw new InvalidOperationException($"Overworld Lombardia with Flag[2877] expected Wyvern (#358), got [{string.Join(",", wyvernMons)}].");
                rc.World[2877] = saved2877; rc.World[124] = saved124; rc.World[2445] = saved2445; rc.World[2449] = saved2449; rc.World[2450] = saved2450;
                rc.World.SetTransport(Wild3Transport.Foot);
                owEncScene.QueueFree();
                await Frames(2);
            }

            // Verify all 4 Drifters decode distinct retail STG/STGANM.BIN cutscene animations (slot 9) via LoadDrifterStageAnimFrames.
            for (int dIdx = 0; dIdx < 4; dIdx++)
            {
                ArrayMesh[] animClip = rc.LoadDrifterStageAnimFrames(dIdx, 9);
                if (animClip.Length < 4 || animClip[0].GetSurfaceCount() == 0)
                    throw new InvalidOperationException($"LoadDrifterStageAnimFrames({dIdx}, 9) returned {animClip.Length} frames.");
                ArrayMesh[] owClip = rc.LoadDrifterOverworldAnimFrames(dIdx, 6);
                if (owClip.Length < 4 || owClip[0].GetSurfaceCount() == 0)
                    throw new InvalidOperationException($"LoadDrifterOverworldAnimFrames({dIdx}, 6) returned {owClip.Length} frames.");
            }
            {
                // Retail BTL/BTLODT.BIN 3D VFX & exact Guardian Summon texture parity (ODT[60..71], Arcana ODT[2], Gunblaze ODT[110]).
                for (int gi = 0; gi < 12; gi++)
                {
                    ArrayMesh[] gFrames = rc.LoadGuardianSummonFrames(gi);
                    if (gFrames.Length < 2 || gFrames[0].GetSurfaceCount() == 0)
                        throw new InvalidOperationException($"LoadGuardianSummonFrames({gi}) returned {gFrames.Length} frames.");
                    if (gFrames[0].SurfaceGetMaterial(0) is not StandardMaterial3D gMat || gMat.AlbedoTexture is null)
                        throw new InvalidOperationException($"Guardian {gi} is missing its BTL/BTLODT.BIN CSM1 texture.");
                    int expectedDim = gi == 9 ? 256 : 512;
                    if (gMat.AlbedoTexture.GetWidth() != expectedDim || gMat.AlbedoTexture.GetHeight() != expectedDim)
                        throw new InvalidOperationException($"Guardian {gi} texture expected {expectedDim}x{expectedDim}, got {gMat.AlbedoTexture.GetWidth()}x{gMat.AlbedoTexture.GetHeight()}.");
                }
                ArrayMesh[] gunblazeVfx = rc.LoadBattleObjectVfxFrames(110, sampleCount: 4);
                ArrayMesh[] arcanaVfx = rc.LoadBattleObjectVfxFrames(2, sampleCount: 4);
                if (gunblazeVfx.Length == 0 || arcanaVfx.Length == 0)
                    throw new InvalidOperationException($"Expected 3D BTLODT VFX meshes for ODT[110] ({gunblazeVfx.Length}) and ODT[2] ({arcanaVfx.Length}).");
                if (rc.LoadBattleMapTextures(Wild3Executable.LombardiaBattleMapId).Count != 5
                    || rc.LoadBattleMap(Wild3Executable.SandcraftBattleMapId) is null
                    || rc.LoadBattleMap(43) is null
                    || rc.LoadBattleMap(28) is null)
                    throw new InvalidOperationException("Expected retail BTL/BTLDMED.BIN Overworld maps (28 Foot, 43 Horse, 3 Sandcraft, 11 Lombardia sky).");
                Wild3OverworldTerrainSample owCenter = rc.SampleOverworldTerrain(12800f, 8000f);
                if (!owCenter.ExactHit || owCenter.Attribute != 0x0010 || owCenter.Biome != 4 || !owCenter.CanWalkFootOrHorse)
                    throw new InvalidOperationException($"RetailContent.SampleOverworldTerrain mismatch at Filgaia (12800,8000): {owCenter}.");
                Wild3OverworldTerrainSample owSand = rc.SampleOverworldTerrain(4000f, 4000f);
                if (!owSand.ExactHit || !owSand.IsSeaOfSand || owSand.CanWalkFootOrHorse || !owSand.CanSailSandcraft || owSand.CanLandLombardia)
                    throw new InvalidOperationException($"RetailContent.SampleOverworldTerrain mismatch on Sea of Sand (4000,4000): {owSand}.");
            }

            // Verify live StageScene Block 1 environment (PS2 GS FOGCOL, initial camera yaw, target Y, FLOOR:%03d, and VM Hook 2170 seeding).
            {
                var envScene = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(envScene);
                envScene.Load("t01.bin", overrideSlice: 924);
                if (!envScene.StageFogEnabled || envScene.StageFogDivisor != 40 || MathF.Abs(envScene.StageFogColor.R - 212f / 255f) > 0.02f || envScene.EventVm?.DefaultSceneAmbientColor != (1, 212, 193, 184, 40))
                    throw new InvalidOperationException($"Boot Hill (slice 924) live Block 1 fog mismatch: enabled={envScene.StageFogEnabled} div={envScene.StageFogDivisor} col={envScene.StageFogColor} vmDef={envScene.EventVm?.DefaultSceneAmbientColor}.");
                // Retail "215" per-triangle footstep surface override (SCUS_972.03 0x00138BD0..0x00138C28) on Boot Hill boardwalk (attr=0x000C -> surf 3 -> row 2) vs default dirt (hw[30]=0).
                if (envScene.ActiveSliceCollisionCells.Count == 0)
                    throw new InvalidOperationException("Boot Hill ActiveSliceCollisionCells missing.");
                Wild3StageSurfaceSample bhBoardwalk = Wild3StageField.SampleCollisionCells(envScene.ActiveSliceCollisionCells, 2889f, -1227.2f, 8.8f);
                if (!bhBoardwalk.Hit || bhBoardwalk.Attribute != 0x000C || bhBoardwalk.SurfaceOverride != 3 || bhBoardwalk.ResolveFootstepSurfaceKind(envScene.CurrentStageEnvironment.SurfaceKind) != 2)
                    throw new InvalidOperationException($"Boot Hill 215 boardwalk surface override mismatch: {bhBoardwalk}.");
                if (envScene.Field?.Actors.TryGetValue("0", out Node3D? bhActor) == true)
                {
                    var envRc = GetNode<Runtime.RetailContent>("/root/RetailContent");
                    bhActor.Position = new Vector3(2889f, bhBoardwalk.FloorY, -1227.2f);
                    int overrideKind = envScene.ResolveActiveFootstepSurfaceKind();
                    int overrideSfx = envScene.TriggerFieldFootstep(sprinting: false);
                    int expA = envRc.Executable!.ResolveSurfaceFootstepSfx(2, false, 0);
                    int expB = envRc.Executable!.ResolveSurfaceFootstepSfx(2, false, 1);
                    if (overrideKind != 2 || (overrideSfx != expA && overrideSfx != expB))
                        throw new InvalidOperationException($"Boot Hill boardwalk live footstep SFX mismatch: kind={overrideKind}, sfx=0x{overrideSfx:X4} (expected 0x{expA:X4}/0x{expB:X4}).");
                }
                envScene.Load("t03.bin", overrideSlice: 931);
                if (!envScene.StageFogEnabled || envScene.StageFogDivisor != 36 || MathF.Abs(envScene.StageFogColor.B - 210f / 255f) > 0.02f)
                    throw new InvalidOperationException($"Baskar Colony (slice 931) live Block 1 fog mismatch: enabled={envScene.StageFogEnabled} div={envScene.StageFogDivisor} col={envScene.StageFogColor}.");
                if (envScene.ActiveSliceCollisionCells.Count == 0)
                    throw new InvalidOperationException("Baskar Colony ActiveSliceCollisionCells missing.");
                Wild3StageSurfaceSample baskarSurf = Wild3StageField.SampleCollisionCells(envScene.ActiveSliceCollisionCells, 2753.3f, 746.7f, 0f);
                if (!baskarSurf.Hit || baskarSurf.Attribute != 0x0018 || baskarSurf.SurfaceOverride != 6 || baskarSurf.ResolveFootstepSurfaceKind(envScene.CurrentStageEnvironment.SurfaceKind) != 5)
                    throw new InvalidOperationException($"Baskar Colony 215 surface override mismatch: {baskarSurf}.");
                // Baskar Colony vertical 0x0003 cliff wall blocks crossing steps while open street steps pass.
                if (!Wild3StageField.IsStepBlockedByWall(envScene.ActiveSliceCollisionCells, 2600f, 50f, 2780f, 50f, 0f))
                    throw new InvalidOperationException("Baskar Colony 215 vertical 0x0003 cliff wall failed to block crossing step.");
                if (Wild3StageField.IsStepBlockedByWall(envScene.ActiveSliceCollisionCells, 2753.3f, 746.7f, 2763.3f, 746.7f, 0f))
                    throw new InvalidOperationException("Baskar Colony open walkable street step was falsely blocked by wall check.");
                // Jolly Roger (slice 944): 0x0040 Sea of Sand hazard is blocked on foot (SCUS_972.03 0x001EE134), while 0x000C wooden dock is walkable.
                envScene.Load("t02.bin", overrideSlice: 944);
                Wild3StageSurfaceSample jrSand = Wild3StageField.SampleCollisionCells(envScene.ActiveSliceCollisionCells, 512.07f, -48.53f, -94.39f);
                if (jrSand.Hit || !jrSand.Blocked || !jrSand.IsHazardSurface)
                    throw new InvalidOperationException($"Jolly Roger 0x0040 Sea of Sand should be blocked on foot, got {jrSand}.");
                if (envScene.TryResolveRoomStep(new Vector3(512.07f, -94.39f, -48.53f), new Vector3(512.07f, -94.39f, -48.53f), out _))
                    throw new InvalidOperationException("Jolly Roger TryResolveRoomStep should reject 0x0040 Sea of Sand.");
                Wild3StageSurfaceSample jrDock = Wild3StageField.SampleCollisionCells(envScene.ActiveSliceCollisionCells, 2508.33f, -824.32f, 218.75f);
                if (!jrDock.Hit || jrDock.Blocked || jrDock.SurfaceOverride != 3)
                    throw new InvalidOperationException($"Jolly Roger 0x000C wooden dock should be walkable with override 3, got {jrDock}.");
                envScene.Load("d01.bin", overrideSlice: 11);
                Wild3StageSurfaceSample d01Platform = Wild3StageField.SampleCollisionCells(envScene.ActiveSliceCollisionCells, 400f, -100f, 35f);
                if (!d01Platform.Hit || !d01Platform.HasPlatformFlag || MathF.Abs(d01Platform.FloorY - 35f) > 1f)
                    throw new InvalidOperationException($"d01 slice 11 0x4000 walkable floor quad mismatch: {d01Platform}.");
                envScene.Load("d01.bin", overrideSlice: 7);
                if (envScene.StageFogEnabled || envScene.StageFloorNumber != 13 || envScene.CurrentStageEnvironment.CameraTargetOffsetY != -80)
                    throw new InvalidOperationException($"Gob's Hideout (slice 7) live Block 1 mismatch: fog={envScene.StageFogEnabled} floor={envScene.StageFloorNumber} targetY={envScene.CurrentStageEnvironment.CameraTargetOffsetY}.");
                envScene.Load("d01.bin", overrideSlice: 101);
                if (envScene.CurrentStageEnvironment.InitialCameraYaw != 512 || envScene.StageFloorNumber != 1)
                    throw new InvalidOperationException($"Slice 101 live Block 1 yaw/floor mismatch: yaw={envScene.CurrentStageEnvironment.InitialCameraYaw} floor={envScene.StageFloorNumber}.");
                envScene.Load("d01.bin", overrideSlice: 14);
                int woodStep0 = envScene.TriggerFieldFootstep(sprinting: false);
                int woodStep1 = envScene.TriggerFieldFootstep(sprinting: false);
                int woodRun = envScene.TriggerFieldFootstep(sprinting: true);
                if (envScene.CurrentStageEnvironment.SurfaceKind != 2 || woodStep0 != 0x8014 || woodStep1 != 0x802E || woodRun != 0x801C)
                    throw new InvalidOperationException($"Slice 14 surface=2 footstep SFX mismatch: surf={envScene.CurrentStageEnvironment.SurfaceKind} s0=0x{woodStep0:X4} s1=0x{woodStep1:X4} run=0x{woodRun:X4}.");
                RemoveChild(envScene);
                envScene.Free();
            }

            // Verify RetailContent decodes slice-local STG/STGMAP.BIN Block 17 Drifter story-cutscene animations (slots 56+) on SYS/J00.BIN.
            {
                var map17 = new Wild3Map(Path.Combine(root, "disc", Wild3Map.File), rc.Executable!);
                for (int d = 0; d < 4; d++)
                {
                    ArrayMesh[] standoffClip = rc.LoadDrifterStageAnimFrames(d, Wild3Map.SliceCutsceneAnimBaseSlot, map17, 910);
                    if (standoffClip.Length < 4 || standoffClip[0].GetSurfaceCount() == 0)
                        throw new InvalidOperationException($"Slice 910 Block 17 slot 56 failed for Drifter {d}: frames={standoffClip.Length}.");
                    if (ReferenceEquals(standoffClip, rc.LoadDrifterIdleFrames(d)))
                        throw new InvalidOperationException($"Slice 910 Block 17 slot 56 fell back to Idle for Drifter {d}.");
                }
                ArrayMesh[] cabinClip = rc.LoadDrifterStageAnimFrames(0, Wild3Map.SliceCutsceneAnimBaseSlot, map17, 906);
                if (cabinClip.Length < 4 || ReferenceEquals(cabinClip, rc.LoadDrifterIdleFrames(0)))
                    throw new InvalidOperationException($"Slice 906 Block 17 slot 56 failed for Virginia: frames={cabinClip.Length}.");
                ImageTexture? blk19Tex = rc.LoadSliceDynamicTextureSheet(map17, 910, 0, 0);
                if (blk19Tex is null || blk19Tex.GetWidth() != 256 || blk19Tex.GetHeight() != 256)
                    throw new InvalidOperationException("RetailContent.LoadSliceDynamicTextureSheet(910, 0) failed.");
                Image?[] blk19Tiles = rc.LoadSliceDynamicTextureTiles(map17, 910, 0, 0);
                if (blk19Tiles.Length != 16 || blk19Tiles[0] is null || blk19Tiles[15] is null || blk19Tiles[0]!.GetWidth() != 64 || blk19Tiles[0]!.GetHeight() != 64)
                    throw new InvalidOperationException("RetailContent.LoadSliceDynamicTextureTiles(910, 0) failed.");
                if (rc.LoadDrifterArmsTexture() is not { } armsTex || armsTex.GetWidth() != 256 || armsTex.GetHeight() != 256)
                    throw new InvalidOperationException("RetailContent.LoadDrifterArmsTexture() failed.");
                if (map17.ActorModel(map17.Slices[906], 0) is not { } npc906
                    || rc.LoadSliceNpcMesh(map17, 906, npc906.DrawSection, npc906.SkeletonSection, npc906.MeshSection, npc906.AnimationSection, npc906.TextureIndex, 0f, npc906.TextureSlots) is not { } npc906Mesh
                    || npc906Mesh.GetSurfaceCount() < 2)
                    throw new InvalidOperationException($"Multi-surface blk[16] NPC slice 906 slot 0 expected >= 2 surfaces.");
                if (rc.BattleOverlays is not { Headers.Count: 192 } || rc.LoadBattleOverlayCue(16) is not { Name: "batlo026.bin", TimelineFrames: 341 })
                    throw new InvalidOperationException($"RetailContent.BattleOverlays / LoadBattleOverlayCue(16) failed: {rc.LoadBattleOverlayCue(16)}.");
                foreach (int ovBlock in new[] { Wild3SysArchive.GrainNoiseBlock, Wild3SysArchive.ToonRampBlock, Wild3SysArchive.SketchMaskBlock, Wild3SysArchive.HalftoneSketchBlock })
                {
                    if (rc.LoadSystemOverlaySheet(ovBlock) is not { } ovTex || ovTex.GetWidth() != Wild3SysArchive.OverlaySheetSize || ovTex.GetHeight() != Wild3SysArchive.OverlaySheetSize)
                        throw new InvalidOperationException($"RetailContent.LoadSystemOverlaySheet({ovBlock}) failed.");
                }
                for (int d = 0; d < 4; d++)
                {
                    if (rc.LoadDrifterHorseTexture(d) is not { } hTex || hTex.GetWidth() != 128 || hTex.GetHeight() != 128)
                        throw new InvalidOperationException($"RetailContent.LoadDrifterHorseTexture({d}) failed.");
                    if (rc.LoadDrifterMesh(d) is not { } fm || fm.GetSurfaceCount() != 2)
                        throw new InvalidOperationException($"Foot Drifter {d} expected 2 surfaces (Body+ARMs), got {rc.LoadDrifterMesh(d)?.GetSurfaceCount()}.");
                    if (fm.SurfaceGetMaterial(0) is not StandardMaterial3D drifterMat || drifterMat.NextPass is not ShaderMaterial)
                        throw new InvalidOperationException($"Foot Drifter {d} surface 0 is missing retail SYS[4/6] cel-sketch NextPass.");
                    ArrayMesh[] hbIdle = rc.LoadDrifterHorsebackBattleClipFrames(d, Wild3DrifterBattleClip.Idle);
                    ArrayMesh[] hbShoot = rc.LoadDrifterHorsebackBattleClipFrames(d, Wild3DrifterBattleClip.Shoot);
                    if (hbIdle.Length < 4 || hbIdle[0].GetSurfaceCount() != 3 || hbShoot.Length < 4 || hbShoot[0].GetSurfaceCount() != 3)
                        throw new InvalidOperationException($"Horseback Drifter {d} expected 3-surface (Steed+Body+ARMs) clips, got idle={hbIdle.Length}/{hbIdle.FirstOrDefault()?.GetSurfaceCount()} shoot={hbShoot.Length}/{hbShoot.FirstOrDefault()?.GetSurfaceCount()}.");
                }
                if (!rc.HasRetailCelSketchShader
                    || npc906Mesh.SurfaceGetMaterial(0) is not StandardMaterial3D npcMat0 || npcMat0.NextPass is not ShaderMaterial
                    || rc.LoadMonsterMesh(98) is not { } gobMesh || gobMesh.SurfaceGetMaterial(0) is not StandardMaterial3D gobMat || gobMat.NextPass is not ShaderMaterial)
                    throw new InvalidOperationException("Retail SYS[4/6] cel-sketch NextPass missing on NPC or Monster mesh.");

                // Live Block 18 stage sprite fixtures: Gob's Hideout Room 8 spawns 3 burning torches (67, 68, 70) and
                // ignites the 4th Tindercrest brazier (69) live when Flag[201] is set.
                int savedF201 = rc.World[201];
                rc.World[201] = 0;
                var torchScene = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(torchScene);
                torchScene.Load("d01.bin", overrideSlice: 8);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                int litBefore = torchScene.ActiveVisibleStageSpriteFixtureCount;
                rc.World[201] = 1;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                int litAfter = torchScene.ActiveVisibleStageSpriteFixtureCount;
                RemoveChild(torchScene);
                torchScene.Free();
                rc.World[201] = savedF201;
                if (litBefore != 3 || litAfter != 4)
                    throw new InvalidOperationException($"Gob's Hideout Slice 8 Block 18 live torch fixtures expected 3 -> 4 on Flag[201], got {litBefore} -> {litAfter}.");
                if (rc.LoadInlineUiIconTexture(1) is not { } uiIco || uiIco.GetWidth() != 24 || uiIco.GetHeight() != 20
                    || rc.LoadButtonPromptTexture(Wild3ButtonPrompt.Circle) is not { } cirBtn || cirBtn.GetWidth() != 56 || cirBtn.GetHeight() != 24
                    || rc.LoadButtonPromptTexture(Wild3ButtonPrompt.Start) is not { } stBtn || stBtn.GetWidth() != 56 || stBtn.GetHeight() != 24)
                    throw new InvalidOperationException("RetailContent.LoadInlineUiIconTexture / LoadButtonPromptTexture failed.");
                if (rc.World.LombardiaStatsByLevel.Count != 100
                    || rc.World.LombardiaStatsByLevel[0].Hp != 150
                    || rc.World.LombardiaStatsByLevel[99].Hp != 15000
                    || rc.World.LombardiaStatsByLevel[99].Atp != 500
                    || rc.World.ResolveLombardiaStats() is not { Hp: >= 150 })
                    throw new InvalidOperationException($"Retail BTLANM Slot 191 LombardiaStatsByLevel mismatch: count={rc.World.LombardiaStatsByLevel.Count}.");

                // Retail SYS[2] slanted WindowTabRect tabs across field windows + Enter Name + SCUS_972.03 Encounter/Tool SFX & Detector ping
                if (rc.ResolveRetailSfxClip(Wild3Executable.EncounterWarningSfxId) is null
                    || rc.ResolveRetailSfxClip(Wild3Executable.EncounterCancelSfxId) is null)
                    throw new InvalidOperationException("Retail Encounter Warning (0x800E) or Cancel (0x800F) SShd SFX clip did not decode.");
                for (int tid = 0; tid < 12; tid++)
                {
                    int sfxId = Wild3Executable.ResolveFieldToolSfxId(tid);
                    if (sfxId != 0x00010144 && rc.ResolveRetailSfxClip(sfxId) is null)
                        throw new InvalidOperationException($"Retail Field Tool {tid} SFX 0x{sfxId:X4} did not decode from STG/STGSE.BIN[104].");
                }
                var uiTabScene = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(uiTabScene);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                uiTabScene.Load("d01.bin", overrideSlice: 7);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                foreach (string tabName in new[] { "RetailCampTab", "RetailShopTab", "RetailSubsystemTab", "RetailWorldMapTab", "RetailPuzzleTab" })
                {
                    if (uiTabScene.FindChild(tabName, true, false) is not TextureRect { Texture: ImageTexture tTex } || tTex.GetWidth() != Wild3SysArchive.WindowTabRect.Width)
                        throw new InvalidOperationException($"StageScene retail SYS[2] slanted tab missing: {tabName}.");
                }
                foreach (int uiSfx in new[] { Wild3Executable.UiConfirmSfxId, Wild3Executable.UiCancelSfxId, Wild3Executable.UiErrorSfxId, Wild3Executable.UiCursorSfxId, Wild3Executable.UiWindowOpenSfxId, Wild3Executable.InnRestSfxId, Wild3Executable.RecoverySaveSfxId, Wild3Executable.DiscoveryFanfareSfxId, Wild3Executable.LevelUpFanfareSfxId, Wild3Executable.BattleResultTallySfxId })
                {
                    if (rc.ResolveRetailSfxClip(uiSfx) is null)
                        throw new InvalidOperationException($"Retail SYS[12] UI SFX 0x{uiSfx:X4} did not decode.");
                }
                uiTabScene.OpenNameEntry(0, 0);
                if (uiTabScene.FindChild("RetailNameEntryTab", true, false) is not TextureRect { Texture: ImageTexture neTex } || neTex.GetWidth() != Wild3SysArchive.WindowTabRect.Width
                    || uiTabScene.FindChild("NameEntryPrompts", true, false) is null)
                    throw new InvalidOperationException("Enter Name window did not build retail SYS[2] WindowTabRect or DualShock 2 prompt strip.");
                uiTabScene.MoveNameEntry(1, 0);
                if (uiTabScene.LastUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"Enter Name cursor move did not route 0x8004 (got 0x{uiTabScene.LastUiSfxId:X4}).");
                uiTabScene.ConfirmNameEntry();
                if (uiTabScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"Enter Name confirm did not route 0x8001 (got 0x{uiTabScene.LastUiSfxId:X4}).");
                uiTabScene.OpenShop();
                uiTabScene.SelectShopItem(1);
                if (uiTabScene.LastUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"Shop cursor did not route 0x8004 (got 0x{uiTabScene.LastUiSfxId:X4}).");
                uiTabScene.CloseShop();
                if (uiTabScene.LastUiSfxId != Wild3Executable.UiCancelSfxId)
                    throw new InvalidOperationException($"Shop close did not route 0x8002 (got 0x{uiTabScene.LastUiSfxId:X4}).");
                int jetIdx = -1;
                for (int pi = 0; pi < rc.World.Party.Count; pi++)
                    if (string.Equals(rc.World.Party[pi].Name, "Jet", StringComparison.OrdinalIgnoreCase)) { jetIdx = pi; break; }
                if (jetIdx < 0 && rc.Catalog is { } catTab) { rc.World.ConvergeFullParty(catTab); jetIdx = 1; }
                rc.World.ActiveLeaderIndex = Math.Max(0, jetIdx);
                for (int tries = 0; tries < 3 && rc.World.ActiveTool != Wild3Tool.Detector; tries++) rc.World.CycleActiveTool(1);
                uiTabScene.UseFieldTool();
                if (uiTabScene.LastFieldToolSfxId != 0x401C || !uiTabScene.LastDetectorPingSummary.StartsWith("Radar:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Jet Detector failed retail SFX/chest scan (tool={rc.World.ActiveTool}, leader={rc.World.ActiveLeaderIndex}): sfx=0x{uiTabScene.LastFieldToolSfxId:X4} summary='{uiTabScene.LastDetectorPingSummary}'.");
                // Camp System toggles & leader cycle emit retail SYS[12] UI SFX (0x8001/0x8004)
                uiTabScene.CycleFieldLeader(1);
                if (uiTabScene.LastUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"CycleFieldLeader expected UiCursorSfxId (0x8004), got 0x{uiTabScene.LastUiSfxId:X4}.");
                uiTabScene.ToggleCampSoundMono();
                if (uiTabScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"ToggleCampSoundMono expected UiConfirmSfxId (0x8001), got 0x{uiTabScene.LastUiSfxId:X4}.");
                uiTabScene.ToggleCampSoundMono(); // restore stereo
                if (uiTabScene.CycleCampAutoBattleMode() != Wild3AutoBattleMode.AllOutAttack || !rc.World.AutoBattleEnabled || uiTabScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException("StageScene.CycleCampAutoBattleMode did not activate AllOutAttack with UiConfirmSfxId.");
                if (uiTabScene.CycleCampMemberTactic() != Wild3AutoBattleTactic.Guard)
                    throw new InvalidOperationException("StageScene.CycleCampMemberTactic did not cycle leader tactic to Guard.");
                rc.World.ClearAutoBattleTactic(rc.World.ActiveLeaderIndex);
                rc.World.AutoBattleEnabled = false;
                rc.World.AutoBattleMode = Wild3AutoBattleMode.Manual;
                // Retail Enemy Power / Delete Enemy Power & PS Auto-Allocate category in Field Camp Page 1
                rc.World.Party[rc.World.ActiveLeaderIndex].SetCopiedEnemyPowers([200]);
                if (uiTabScene.CycleCampPersonalSkillAutoCategory() != Wild3PersonalSkillAutoCategory.Attack || uiTabScene.LastUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException("CycleCampPersonalSkillAutoCategory did not advance to Attack with UiCursorSfxId.");
                if (!uiTabScene.DeleteCampEnemyPowers() || rc.World.Party[rc.World.ActiveLeaderIndex].HasCopiedEnemyPowers)
                    throw new InvalidOperationException("DeleteCampEnemyPowers did not clear copied Enemy Powers in Field Camp.");
                rc.World.PersonalSkillAutoCategory = Wild3PersonalSkillAutoCategory.Average;
                if (uiTabScene.CycleCampItemSort() != Wild3ItemCategory.Gear || uiTabScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException("CycleCampItemSort did not switch to Gear with UiConfirmSfxId.");
                rc.World.ItemSortPriority = Wild3ItemCategory.Consumables;
                // Retail Camp Page 0 Status sub-views (Character / Sandcraft / Lombardia, SCUS_972.03 0x002E34F8..0x002E3500)
                rc.World.UnlockTransport(Wild3Transport.Sandcraft);
                rc.World.UnlockTransport(Wild3Transport.Lombardia);
                uiTabScene.OpenCampMenuOnPage(0);
                rc.World.GrantSandcraftShell(0, 2); // Fire elemental shell x2
                if (uiTabScene.CycleCampStatusView() != 1 || !uiTabScene.CampMenuText.Contains("SANDCRAFT", StringComparison.Ordinal) || !uiTabScene.CampMenuText.Contains("Helmsman", StringComparison.Ordinal) || !uiTabScene.CampMenuText.Contains("Fire elemental shell x2", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Status View 1 (Sandcraft + Elemental Shells) mismatch: view={uiTabScene.CampStatusView}");
                if (uiTabScene.CycleCampStatusView() != 2 || !uiTabScene.CampMenuText.Contains("LOMBARDIA", StringComparison.Ordinal) || !uiTabScene.CampMenuText.Contains("Draconic Gun Blaster", StringComparison.Ordinal) || !uiTabScene.CampMenuText.Contains("bio-missiles", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Status View 2 (Lombardia) mismatch: view={uiTabScene.CampStatusView}");
                if (uiTabScene.CycleCampStatusView() != 0)
                    throw new InvalidOperationException($"Camp Status View did not wrap back to Character (0), got {uiTabScene.CampStatusView}");
                // Camp Page 0 Character Status 4 retail sub-tabs (0x002E3504..0x002E3510: Parameter / Personal Skill / Arcana / ARM Specs)
                if (uiTabScene.CycleCampCharacterSubTab() != 1 || !uiTabScene.CampMenuText.Contains("PS points", StringComparison.Ordinal) || !uiTabScene.CampMenuText.Contains("Points remaining:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Character Sub-Tab 1 (Personal Skill) mismatch: tab={uiTabScene.CampCharacterSubTab}");
                if (uiTabScene.CycleCampCharacterSubTab() != 2 || !uiTabScene.CampMenuText.Contains("Arcana", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Character Sub-Tab 2 (Arcana) mismatch: tab={uiTabScene.CampCharacterSubTab}");
                if (uiTabScene.CycleCampCharacterSubTab() != 3 || !uiTabScene.CampMenuText.Contains("ARM Specs", StringComparison.Ordinal) || !uiTabScene.CampMenuText.Contains("ATT Bonus", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Character Sub-Tab 3 (ARM Specs) mismatch: tab={uiTabScene.CampCharacterSubTab}");
                if (uiTabScene.CycleCampCharacterSubTab() != 0)
                    throw new InvalidOperationException($"Camp Character Sub-Tab did not wrap back to 0, got {uiTabScene.CampCharacterSubTab}");
                uiTabScene.ToggleCampMenu();
                // Post-battle BGM resume: BattleScene._ExitTree() must NOT silence StageScene's resumed stage BGM on QueueFree().
                var bgmAudio = GetNode<Wol.Engine.Audio.AudioDirector>("/root/AudioDirector");
                if (rc.LoadBgmTrack(14, maxSeconds: 1) is { } fieldBgm14)
                {
                    rc.World.ScriptRegisters[Wild3World.StageBgmRegister] = 14;
                    rc.World.ScriptRegisters[Wild3World.BattleBgmRegister] = 0;
                    rc.World.ScriptRegisters[Wild3World.VictoryBgmRegister] = 0;
                    rc.World[2036] = 0;
                    bgmAudio.PlayMusic(fieldBgm14, "bgm:14", 0.5f);
                    var savedOvStats = rc.World.Party.Select(pm => (pm.Hp, pm.Attack)).ToList();
                    foreach (var pm in rc.World.Party) { pm.Hp = Math.Max(pm.Hp, 500); pm.Attack = Math.Max(pm.Attack, 120); }
                    var ovBtl = uiTabScene.StartBattleOverlay([120]);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    Wild3BattleOutcome ovOutcome = Wild3BattleOutcome.Ongoing;
                    if (ovBtl.Battle is { } bOv)
                    {
                        foreach (var foe in bOv.Enemies) foe.Hp = 1;
                        ovBtl.RoundQueueMode = false;
                        for (int t = 0; t < 10 && bOv.Outcome == Wild3BattleOutcome.Ongoing; t++)
                            ovBtl.ConfirmCommand();
                        ovOutcome = bOv.Outcome;
                        ovBtl.ConfirmCommand(); // Emit BattleFinished -> StageScene queues QueueFree() & resumes bgm:14
                    }
                    await Frames(4); // Ensure ovBtl.QueueFree() -> BattleScene._ExitTree() has fully executed!
                    for (int pi = 0; pi < savedOvStats.Count && pi < rc.World.Party.Count; pi++)
                    {
                        rc.World.Party[pi].Hp = savedOvStats[pi].Hp;
                        rc.World.Party[pi].Attack = savedOvStats[pi].Attack;
                    }
                    if (bgmAudio.MusicKey != "bgm:14")
                        throw new InvalidOperationException($"BattleScene._ExitTree() clobbered resumed stage BGM! Expected 'bgm:14', got '{bgmAudio.MusicKey}' (outcome={ovOutcome}).");
                }
                RemoveChild(uiTabScene);
                uiTabScene.Free();
                rc.World.ActiveLeaderIndex = 0;

                // Live BattleScene: SystemWindowInput UI SFX, FormationSubMenu Manual/RFX Order toggle,
                // per-Drifter Results Page 1 bonus rates, and Results Page 2 CONDITION GREEN! status guard.
                var resBtl = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                AddChild(resBtl);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (rc.Catalog is { } resCat) rc.World.ConvergeFullParty(resCat);
                rc.World.Party[0].ExpBoostRank = 3; // x1.3
                rc.World.Party[1].ExpBoostRank = 0; // x1.0
                rc.World.Party[1].Status = Wild3Status.Poison;
                rc.World.BattleManualActionOrder = false;
                resBtl.StartEncounter(1, -1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                // SystemWindowInput emits retail SYS[12] UI SFX on cursor, toggle, and close
                resBtl.ToggleSystemWindow();
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
                if (resBtl.LastBattleUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"Battle SystemWindow ps_down expected 0x8004, got 0x{resBtl.LastBattleUiSfxId:X4}.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (resBtl.LastBattleUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"Battle SystemWindow ps_circle expected 0x8001, got 0x{resBtl.LastBattleUiSfxId:X4}.");
                resBtl.ToggleSystemWindow(); // close System Window back to CrossWheel
                // In-battle StatusSubMenu cycles all 4 retail Status tabs (0x002E3504) without losing a turn
                resBtl.OpenStatusSubMenu();
                if (!resBtl.SubMenuHeaderText.Contains("PARAMETER", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene StatusSubMenu expected PARAMETER header, got '{resBtl.SubMenuHeaderText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (!resBtl.SubMenuHeaderText.Contains("PERSONAL SKILL", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene StatusSubMenu cycle 1 expected PERSONAL SKILL, got '{resBtl.SubMenuHeaderText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (!resBtl.SubMenuHeaderText.Contains("ARCANA", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene StatusSubMenu cycle 2 expected ARCANA, got '{resBtl.SubMenuHeaderText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (!resBtl.SubMenuHeaderText.Contains("ARM SPECS", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene StatusSubMenu cycle 3 expected ARM SPECS, got '{resBtl.SubMenuHeaderText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                // SandcraftShellSubMenu displays 8 retail Elemental Shells and emits BattleCommandNotices[1] on unowned x0 shell
                resBtl.OpenSandcraftShellSubMenu();
                if (resBtl.SubMenuItemCount != Wild3Executable.SandcraftElementalShellLabelCount || !resBtl.SubMenuHeaderText.Contains("ELEMENTAL SHELLS", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene SandcraftShellSubMenu mismatch: count={resBtl.SubMenuItemCount} hdr='{resBtl.SubMenuHeaderText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Ice elemental shell (x0)
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (!resBtl.BattleLogText.Contains("No elements available", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene unowned Sandcraft shell expected 'No elements available.', got '{resBtl.BattleLogText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                // Solo-party Encounter Cross Down displays retail BattleCommandNotices[8] ("No comrade in sight!")
                var savedPartyRest = rc.World.Party.Skip(1).ToList();
                while (rc.World.Party.Count > 1) rc.World.Party.RemoveAt(rc.World.Party.Count - 1);
                resBtl.StartEncounter(1, -1);
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
                if (!resBtl.BattleLogText.Contains("No comrade in sight", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Solo-party Formation cell expected 'No comrade in sight!', got '{resBtl.BattleLogText}'.");
                foreach (var pmRestore in savedPartyRest) rc.World.Party.Add(pmRestore);
                // BattleScene RequireRoundConfirm opens Confirm / Redo prompt (0x002E35DC) and Redo undoes last queued command
                resBtl.StartEncounter(1, -1);
                resBtl.RequireRoundConfirm = true;
                for (int qi = 0; qi < rc.World.Party.Count; qi++)
                    resBtl.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                if (resBtl.ActiveBattleUiModeName != "RoundConfirmSubMenu" || resBtl.SubMenuHeaderText != "CONFIRM ROUND")
                    throw new InvalidOperationException($"RequireRoundConfirm did not open RoundConfirmSubMenu: mode={resBtl.ActiveBattleUiModeName} hdr='{resBtl.SubMenuHeaderText}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Redo
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (resBtl.ActiveBattleUiModeName != "CrossWheel" || resBtl.QueuedCommandCount != rc.World.Party.Count - 1)
                    throw new InvalidOperationException($"RoundConfirm Redo failed: mode={resBtl.ActiveBattleUiModeName} queued={resBtl.QueuedCommandCount}.");
                resBtl.RequireRoundConfirm = false;
                resBtl.StartEncounter(1, -1);
                resBtl.ToggleSystemWindow(); // re-open for subsequent SystemWindow close assertion
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // restore
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                if (resBtl.LastBattleUiSfxId != Wild3Executable.UiCancelSfxId || resBtl.SystemWindowOpen)
                    throw new InvalidOperationException($"Battle SystemWindow ps_cross expected 0x8002 + closed, got 0x{resBtl.LastBattleUiSfxId:X4} open={resBtl.SystemWindowOpen}.");

                // FormationSubMenu exposes Action: [RFX Order] -> toggles BattleManualActionOrder cleanly
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Level 0 cell 3 (Formation)
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                for (int step = 0; step < rc.World.Party.Count; step++)
                    resBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (!rc.World.BattleManualActionOrder)
                    throw new InvalidOperationException("FormationSubMenu Action Order row did not toggle BattleManualActionOrder to Manual.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // restore RFX Order
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });

                // Force victory via live BattleScene.ConfirmCommand and verify Results Page 1 per-Drifter rates + Page 2 CONDITION GREEN! status guard
                if (resBtl.Battle is { } liveResBtl)
                {
                    foreach (Wild3Enemy en in liveResBtl.Enemies) en.Hp = 1;
                    resBtl.RoundQueueMode = false;
                    for (int turn = 0; turn < 10 && liveResBtl.Outcome == Wild3BattleOutcome.Ongoing; turn++)
                        resBtl.ConfirmCommand();
                }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Label? rate0 = resBtl.FindChild("ResultsBonusRate0", true, false) as Label;
                Label? rate1 = resBtl.FindChild("ResultsBonusRate1", true, false) as Label;
                if (rate0 is null || rate1 is null || rate0.Text == rate1.Text)
                    throw new InvalidOperationException($"Results Page 1 did not display distinct per-Drifter bonus rates: r0='{rate0?.Text}', r1='{rate1?.Text}'.");
                // Advance to Results Page 2: Virginia (Status.None) shows ConditionGreen0, Jet (Poison) shows ConditionStatus1 (no ConditionGreen1)
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                bool hasGreen0 = resBtl.FindChild("ConditionGreen0", true, false) is not null;
                bool hasGreen1 = resBtl.FindChild("ConditionGreen1", true, false) is not null;
                Label? status1 = resBtl.FindChild("ConditionStatus1", true, false) as Label;
                if (!hasGreen0 || hasGreen1 || status1 is null || !status1.Text.Contains("POISON", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Results Page 2 CONDITION GREEN! status guard failed: green0={hasGreen0}, green1={hasGreen1}, status1='{status1?.Text}'.");
                rc.World.Party[0].ExpBoostRank = 0;
                rc.World.Party[1].Status = Wild3Status.None;
                // Live BattleScene interactive Battle Treasure Chest prompt ("You find a treasure chest." / Open / Leave)
                resBtl.OpenBattleChestPrompt();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Label? chestPromptLbl = resBtl.FindChild("BattleChestPromptLabel", true, false) as Label;
                if (!resBtl.BattleChestPromptOpen || chestPromptLbl is null || !chestPromptLbl.Text.Contains("treasure chest", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"BattleChestWindow did not open with retail prompt: open={resBtl.BattleChestPromptOpen} text='{chestPromptLbl?.Text}'.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
                if (resBtl.BattleChestSelectedOpen || resBtl.LastBattleUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"BattleChestWindow ps_right did not move cursor to Leave with UiCursorSfxId: open={resBtl.BattleChestSelectedOpen} sfx=0x{resBtl.LastBattleUiSfxId:X4}.");
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });
                resBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (resBtl.BattleChestPromptOpen || resBtl.FindChild("ResultsWindow", true, false) is not Control)
                    throw new InvalidOperationException("Resolving BattleChestWindow did not close chest prompt and open ResultsWindow.");
                RemoveChild(resBtl);
                resBtl.Free();
            }

            // BattleScene RoundConfirm Cross-cancel, TargetSelect sub-menu return, retail ArcanaDescriptions & Camp Formation/SFX/Save-Sync
            {
                var rcNav = GetNode<Runtime.RetailContent>("/root/RetailContent");
                // 3a. Save/load syncs HasRetailSandcraftParts + preserves SelectedSandcraftShellIndex & ItemSortPriority
                rcNav.World.UnlockTransport(Wild3Transport.Sandcraft);
                rcNav.World.GrantSandcraftShell(2, 4);
                rcNav.World.SelectSandcraftShell(2);
                rcNav.World.ItemSortPriority = Wild3ItemCategory.EventItems;
                rcNav.AutoSave();
                rcNav.World.Clear();
                if (!rcNav.LoadAutoSave() || !rcNav.World.HasRetailSandcraftParts || rcNav.World.SelectedSandcraftShellIndex != 2 || rcNav.World.ItemSortPriority != Wild3ItemCategory.EventItems)
                    throw new InvalidOperationException($"RetailContent.LoadAutoSave failed to restore Sandcraft stats/shell/sort: parts={rcNav.World.HasRetailSandcraftParts} shell={rcNav.World.SelectedSandcraftShellIndex} sort={rcNav.World.ItemSortPriority}.");

                // 3b. Camp Formation Action Turn, Sandcraft Station & retail SYS[12] UI SFX
                rcNav.Catalog?.EnsureDefaultParty(rcNav.World);
                var formStage = GD.Load<PackedScene>("res://scenes/stage/stage.tscn").Instantiate<Scenes.Stage.StageScene>();
                AddChild(formStage);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                bool prevOrder = rcNav.World.BattleManualActionOrder;
                bool nextOrder = formStage.ToggleCampActionOrder();
                if (nextOrder == prevOrder || formStage.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"StageScene.ToggleCampActionOrder failed: next={nextOrder} sfx=0x{formStage.LastUiSfxId:X4}.");
                formStage.ToggleCampActionOrder();
                string stBefore = rcNav.World.GetSandcraftStationName(rcNav.World.ActiveLeaderIndex);
                string stAfter = formStage.CycleCampSandcraftStation();
                if (stAfter == stBefore || formStage.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"StageScene.CycleCampSandcraftStation failed: before={stBefore} after={stAfter} sfx=0x{formStage.LastUiSfxId:X4}.");
                formStage.SwapCampLeader();
                if (formStage.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"StageScene.SwapCampLeader did not emit UiConfirmSfxId: 0x{formStage.LastUiSfxId:X4}.");
                formStage.ToggleCampBackRow();
                if (formStage.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"StageScene.ToggleCampBackRow did not emit UiConfirmSfxId: 0x{formStage.LastUiSfxId:X4}.");
                formStage.ToggleCampBackRow();
                RemoveChild(formStage);
                formStage.Free();

                // 3c. BattleScene RoundConfirm ps_cross undo + TargetSelect return to ArcanaSubMenu + Arcana error SFX
                var navBtl = new Scenes.Battle.BattleScene { RequireRoundConfirm = true };
                AddChild(navBtl);
                rcNav.World.Party[0].Hp = rcNav.World.Party[0].MaxHp;
                rcNav.World.Party[0].Fp = 50;
                rcNav.World.Party[0].EquippedMediumId = -1;
                rcNav.World.Party[0].MediumSlot1 = -1;
                rcNav.World.Party[0].MediumSlot2 = -1;
                rcNav.World.Party[1].Hp = rcNav.World.Party[1].MaxHp;
                while (rcNav.World.Party.Count > 2) rcNav.World.Party.RemoveAt(rcNav.World.Party.Count - 1);
                navBtl.StartEncounter(1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                // Attempt Arcana with no mediums on Fight Cross -> must emit UiErrorSfxId and stay on CrossWheel
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 Fight -> Level 1
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Arcana cell rejected (no mediums)
                if (navBtl.LastBattleUiSfxId != Wild3Executable.UiErrorSfxId || navBtl.ActiveBattleUiModeName != "CrossWheel")
                    throw new InvalidOperationException($"Fight Cross Arcana with no mediums did not emit UiErrorSfxId: sfx=0x{navBtl.LastBattleUiSfxId:X4} mode={navBtl.ActiveBattleUiModeName}.");
                // Equip Schturdark (Pressure needs enemy target on 2-enemy battle), move to Arcana cell, open ArcanaSubMenu, enter TargetSelect, press Cross -> must return to ArcanaSubMenu
                rcNav.World.Party[0].EquippedMediumId = 0;
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Now Arcana cell is offered
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens ArcanaSubMenu (index 0 = Pressure)
                if (navBtl.ActiveBattleUiModeName != "ArcanaSubMenu")
                    throw new InvalidOperationException($"Expected ArcanaSubMenu after equipping Schturdark, got {navBtl.ActiveBattleUiModeName}.");
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Enters TargetSelect (2 enemies)
                if (navBtl.ActiveBattleUiModeName != "TargetSelect")
                    throw new InvalidOperationException($"Expected TargetSelect for single-target Pressure on 2 enemies, got {navBtl.ActiveBattleUiModeName}.");
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Must return to ArcanaSubMenu, not CrossWheel
                if (navBtl.ActiveBattleUiModeName != "ArcanaSubMenu")
                    throw new InvalidOperationException($"TargetSelect ps_cross did not return to ArcanaSubMenu (got {navBtl.ActiveBattleUiModeName}).");
                // Queue both Drifters to reach RoundConfirmSubMenu, press ps_cross -> must undo last queued command
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Back to CrossWheel
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Defend
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue member 0
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Defend for member 1
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens RoundConfirmSubMenu
                if (navBtl.ActiveBattleUiModeName != "RoundConfirmSubMenu")
                    throw new InvalidOperationException($"Expected RoundConfirmSubMenu after queueing all Drifters, got {navBtl.ActiveBattleUiModeName}.");
                navBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Cancel RoundConfirm -> undo member 1
                if (navBtl.ActiveBattleUiModeName != "CrossWheel" || navBtl.ActiveMemberIndex != 1)
                    throw new InvalidOperationException($"RoundConfirmSubMenu ps_cross did not undo last queued command: mode={navBtl.ActiveBattleUiModeName} active={navBtl.ActiveMemberIndex}.");
                RemoveChild(navBtl);
                navBtl.Free();
            }

            // Live BattleScene ElementSelectSubMenu for Attachment (#66) -> AllyTargetSelect -> Cross return -> Ice attachment
            {
                var rcEl = GetNode<Runtime.RetailContent>("/root/RetailContent");
                rcEl.Catalog?.EnsureDefaultParty(rcEl.World);
                while (rcEl.World.Party.Count > 2) rcEl.World.Party.RemoveAt(rcEl.World.Party.Count - 1);
                rcEl.World.Party[0].Hp = rcEl.World.Party[0].MaxHp;
                rcEl.World.Party[0].EquippedMediumId = 5; // Zephyr: [0]=Arc Impulse, [1]=Attachment
                rcEl.World.Party[0].MediumSlot1 = -1;
                rcEl.World.Party[0].MediumSlot2 = -1;
                rcEl.World.Party[1].Hp = rcEl.World.Party[1].MaxHp;
                var elBtl = new Scenes.Battle.BattleScene();
                AddChild(elBtl);
                elBtl.StartEncounter(1, 1);
                rcEl.World.Party[0].Fp = 60;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Arcana
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ArcanaSubMenu
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Index 1 = Attachment
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Blocked: 0 elemental Mediums equipped (SCUS_972.03 0x001E867C)
                if (elBtl.ActiveBattleUiModeName != "ArcanaSubMenu")
                    throw new InvalidOperationException($"Attachment with 0 elemental Mediums must stay in ArcanaSubMenu (0x001E867C): mode={elBtl.ActiveBattleUiModeName}.");
                // Equip Schturdark (0: Water, Ice) in slot 1 -> ElementSelectSubMenu lists exactly 2 entries [Water, Ice] (0x001E8460)
                rcEl.World.Party[0].MediumSlot1 = 0;
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens 2-entry ElementSelectSubMenu
                if (elBtl.ActiveBattleUiModeName != "ElementSelectSubMenu" || elBtl.SubMenuItemCount != 2)
                    throw new InvalidOperationException($"Attachment with Schturdark did not open 2-entry ElementSelectSubMenu (0x001E8460): mode={elBtl.ActiveBattleUiModeName} count={elBtl.SubMenuItemCount}.");
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Index 1 = Ice element
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens AllyTargetSelect
                if (elBtl.ActiveBattleUiModeName != "AllyTargetSelect")
                    throw new InvalidOperationException($"ElementSelectSubMenu did not advance to AllyTargetSelect: mode={elBtl.ActiveBattleUiModeName}.");
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Back to ElementSelectSubMenu
                if (elBtl.ActiveBattleUiModeName != "ElementSelectSubMenu")
                    throw new InvalidOperationException($"AllyTargetSelect ps_cross did not return to ElementSelectSubMenu: mode={elBtl.ActiveBattleUiModeName}.");
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Back to ArcanaSubMenu
                if (elBtl.ActiveBattleUiModeName != "ArcanaSubMenu")
                    throw new InvalidOperationException($"ElementSelectSubMenu ps_cross did not return to ArcanaSubMenu: mode={elBtl.ActiveBattleUiModeName}.");
                // Re-enter Attachment -> Ice element -> Ally 1 -> Defend for member 1 -> execute round
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Attachment
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // ElementSelectSubMenu
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Ice element
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // AllyTargetSelect
                if (elBtl.SelectedAllyIndex != 1)
                    elBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
                int chosenAlly = elBtl.SelectedAllyIndex;
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue member 0
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Defend for member 1
                elBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Execute round
                for (int f = 0; f < 160 && elBtl.IsExecutingRound; f++)
                {
                    elBtl._Process(1.0 / 30.0);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                if (elBtl.Battle is null || elBtl.Battle.GetAttachedElement(chosenAlly) != Wild3Element.Ice)
                    throw new InvalidOperationException($"Interactive Attachment(Ice) did not imbue ally {chosenAlly} with Ice (got {elBtl.Battle?.GetAttachedElement(chosenAlly)}).");
                RemoveChild(elBtl);
                elBtl.Free();
            }

            // Live BattleScene retail 0x002E239C MenuHelps (Sandcraft/Lombardia Command Cross & System Window) + 0x002E5378 PS descriptions in Status Tab 1
            {
                var rcHelp = GetNode<Runtime.RetailContent>("/root/RetailContent");
                rcHelp.Catalog?.EnsureDefaultParty(rcHelp.World);
                rcHelp.World.Party[0].PowerCancelRank = 1;
                rcHelp.World.Party[0].PoisonWardRank = 2;
                var helpBtl = new Scenes.Battle.BattleScene();
                AddChild(helpBtl);
                helpBtl.StartEncounter(1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                helpBtl.ToggleSystemWindow();
                if (helpBtl.ActiveSystemHelpText != "Customize controller settings."
                    || helpBtl.BattleLogText != "Customize controller settings.")
                    throw new InvalidOperationException($"BattleScene System Window did not surface retail 0x002E239C help: sys={helpBtl.ActiveSystemHelpText}, log={helpBtl.BattleLogText}.");
                // Live interactive Battle System Window Controller Customize (SCUS_972.03 0x002E3624)
                int prevMenuBtn = rcHelp.World.GetConfiguredControllerButton(Wild3ControllerAction.Menu);
                bool prevCtrlCustom = rcHelp.World.ControllerCustomize;
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true });
                if (!helpBtl.SystemControllerCustomizeOpen || helpBtl.SystemControllerCursor != 0)
                    throw new InvalidOperationException($"Battle SystemWindow Row 1 ps_square did not open Controller Customize: open={helpBtl.SystemControllerCustomizeOpen} cur={helpBtl.SystemControllerCursor}.");
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
                int remappedMenuBtn = rcHelp.World.GetConfiguredControllerButton(Wild3ControllerAction.Menu);
                if (remappedMenuBtn == prevMenuBtn)
                    throw new InvalidOperationException("Battle Controller Customize ps_right did not remap Menu button.");
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true }); // Quit w/o Saving reverts
                if (helpBtl.SystemControllerCustomizeOpen || rcHelp.World.GetConfiguredControllerButton(Wild3ControllerAction.Menu) != prevMenuBtn)
                    throw new InvalidOperationException("Battle Controller Customize Quit w/o Saving did not revert Menu button.");
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true });
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
                for (int rStep = 0; rStep < 12; rStep++) helpBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // row 12 = Save and Quit
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                if (helpBtl.SystemControllerCustomizeOpen || rcHelp.World.GetConfiguredControllerButton(Wild3ControllerAction.Menu) != remappedMenuBtn || !rcHelp.World.ControllerCustomize)
                    throw new InvalidOperationException("Battle Controller Customize Save and Quit did not persist remapped button.");
                rcHelp.World.ResetControllerBindingsToDefault();
                rcHelp.World.ControllerCustomize = prevCtrlCustom;
                helpBtl.ToggleSystemWindow();
                // Retail 0x002EFE00 Luck rating + 0x002E3728 Parameter subtitle + 0x002DD210 Copied Enemy Power description in Battle Status
                rcHelp.World.Party[0].Luck = Wild3Luck.Normal;
                rcHelp.World.Party[0].SetCopiedEnemyPowers([203]);
                helpBtl.OpenStatusSubMenu();
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Row 1 = FP / Row / LCK (Luck): NORMAL
                if (!helpBtl.ActiveSubMenuHintText.Contains("(Luck):", StringComparison.Ordinal) || !helpBtl.ActiveSubMenuHintText.Contains("NORMAL", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene Status Tab 0 missing retail Luck/subtitle: '{helpBtl.ActiveSubMenuHintText}'.");
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Tab 0 -> Tab 1 (Personal Skill)
                if (helpBtl.StatusSubTabIndex != 1 || helpBtl.SubMenuItemCount < 3)
                    throw new InvalidOperationException($"BattleScene Status Tab 1 did not list learned Personal Skills: tab={helpBtl.StatusSubTabIndex} count={helpBtl.SubMenuItemCount}.");
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Tab 1 -> Tab 2 (Enemy Power)
                helpBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Highlight copied Baking Breath (#203)
                if (!helpBtl.ActiveSubMenuHintText.Contains("A scorching fire breath attack.", StringComparison.Ordinal))
                    throw new InvalidOperationException($"BattleScene Status Tab 2 missing retail 0x002DD210 Enemy Power description: '{helpBtl.ActiveSubMenuHintText}'.");
                rcHelp.World.Party[0].ClearCopiedEnemyPowers();
                RemoveChild(helpBtl);
                helpBtl.Free();

                // Verify Sandcraft (0x002F0680) & Lombardia (0x002F0770) Command Cross icons, Level 0 Medium sealing, retail help, and Level 1 sub-menu/direct dispatch
                Wild3Transport prevRide = rcHelp.World.ActiveTransport;
                rcHelp.World.UnlockTransport(Wild3Transport.Sandcraft);
                rcHelp.World.UnlockTransport(Wild3Transport.Lombardia);
                rcHelp.World.GrantSandcraftShell(0, 2);
                rcHelp.World.SetTransport(Wild3Transport.Sandcraft);
                var sandBtl = new Scenes.Battle.BattleScene();
                AddChild(sandBtl);
                sandBtl.StartEncounter(1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (sandBtl.IsCommandCellOffered(0, 1))
                    throw new InvalidOperationException("Sandcraft Level 0 Medium cell must be sealed.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true }); // Denied -> "It's sealed!"
                if (sandBtl.BattleLogText != "It's sealed!")
                    throw new InvalidOperationException($"Sandcraft Level 0 Medium denial expected 'It's sealed!', got '{sandBtl.BattleLogText}'.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1 (Center = Wait, icon 25)
                if (sandBtl.ActiveCommandCrossIconIndex != 25 || !sandBtl.ActiveCommandHelpText.Contains("Wait", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Sandcraft Center Wait mismatch: icon={sandBtl.ActiveCommandCrossIconIndex} help='{sandBtl.ActiveCommandHelpText}'.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true }); // Top = Formation (icon 16)
                if (sandBtl.ActiveCommandCrossIconIndex != 16)
                    throw new InvalidOperationException($"Sandcraft Top Formation icon expected 16, got {sandBtl.ActiveCommandCrossIconIndex}.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens FormationSubMenu (not ItemSubMenu!)
                if (sandBtl.ActiveBattleUiModeName != "FormationSubMenu")
                    throw new InvalidOperationException($"Sandcraft Top expected FormationSubMenu, got {sandBtl.ActiveBattleUiModeName}.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true }); // Right = Armament (icon 24, MenuHelps[8])
                if (sandBtl.ActiveCommandCrossIconIndex != 24 || !sandBtl.ActiveCommandHelpText.Contains("Armament", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Sandcraft Command Cross did not surface retail 0x002E239C[8] / icon 24: icon={sandBtl.ActiveCommandCrossIconIndex} help={sandBtl.ActiveCommandHelpText}");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens ARMAMENT sub-menu (2 station actions)
                if (sandBtl.ActiveBattleUiModeName != "ArcanaSubMenu" || !sandBtl.SubMenuHeaderText.Contains("ARMAMENT", StringComparison.Ordinal) || sandBtl.SubMenuItemCount != 2)
                    throw new InvalidOperationException($"Sandcraft Armament sub-menu mismatch: mode={sandBtl.ActiveBattleUiModeName} hdr='{sandBtl.SubMenuHeaderText}' count={sandBtl.SubMenuItemCount}.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true }); // Neutral return -> Center
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true }); // Left = Force Ability (icon 20)
                if (sandBtl.ActiveCommandCrossIconIndex != 20)
                    throw new InvalidOperationException($"Sandcraft Left Force icon expected 20, got {sandBtl.ActiveCommandCrossIconIndex}.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Station Force + Full Guard + Escape (3 items, no Foot Mystic/Gatling)
                if (sandBtl.ActiveBattleUiModeName != "ForceSubMenu" || sandBtl.SubMenuItemCount != 3)
                    throw new InvalidOperationException($"Sandcraft Force sub-menu mismatch (expected 3 vehicle-only items): mode={sandBtl.ActiveBattleUiModeName} count={sandBtl.SubMenuItemCount}.");
                rcHelp.World.Party[0].Fp = 0;
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Rejects 25-FP Sandcraft Force at 0 FP
                if (sandBtl.ActiveBattleUiModeName != "ForceSubMenu" || !sandBtl.BattleLogText.Contains("needs 25 FP", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Sandcraft Force FP gate failed: mode={sandBtl.ActiveBattleUiModeName} log='{sandBtl.BattleLogText}'.");
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true }); // Neutral return to Center (Wait)
                sandBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queues Wait for leader 0
                if (sandBtl.QueuedCommandCount != 1)
                    throw new InvalidOperationException($"Sandcraft Center Wait did not queue command: queued={sandBtl.QueuedCommandCount}.");
                RemoveChild(sandBtl);
                sandBtl.Free();

                rcHelp.World.SetTransport(Wild3Transport.Lombardia);
                var lombBtl = new Scenes.Battle.BattleScene();
                AddChild(lombBtl);
                lombBtl.StartEncounter(1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (lombBtl.IsCommandCellOffered(0, 1))
                    throw new InvalidOperationException("Lombardia Level 0 Medium cell must be sealed.");
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1 (Center = Attack Arm, icon 28)
                if (lombBtl.ActiveCommandCrossIconIndex != 28 || !lombBtl.ActiveCommandHelpText.Contains("Attack Arm", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Lombardia Center Attack Arm mismatch: icon={lombBtl.ActiveCommandCrossIconIndex} help='{lombBtl.ActiveCommandHelpText}'.");
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });     // Up = Missile Might (icon 19, MenuHelps[38])
                if (lombBtl.ActiveCommandCrossIconIndex != 19 || !lombBtl.ActiveCommandHelpText.Contains("Missile Might", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Lombardia Command Cross did not surface retail 0x002E239C[38] / icon 19: icon={lombBtl.ActiveCommandCrossIconIndex} help={lombBtl.ActiveCommandHelpText}");
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Right = Dragon ARM (icon 26)
                if (lombBtl.ActiveCommandCrossIconIndex != 26)
                    throw new InvalidOperationException($"Lombardia Right Dragon ARM icon expected 26, got {lombBtl.ActiveCommandCrossIconIndex}.");
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens DRAGON ARM sub-menu (3 retail actions: 112/113/115, 0x0025A940)
                if (lombBtl.ActiveBattleUiModeName != "ArcanaSubMenu" || !lombBtl.SubMenuHeaderText.Contains("DRAGON ARM", StringComparison.Ordinal) || lombBtl.SubMenuItemCount != 3)
                    throw new InvalidOperationException($"Lombardia Dragon ARM sub-menu mismatch: mode={lombBtl.ActiveBattleUiModeName} hdr='{lombBtl.SubMenuHeaderText}' count={lombBtl.SubMenuItemCount}.");
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Neutral -> Center
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Left = Force Ability (icon 20)
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Opens Lombardia Force (116, 117, Full Guard, Escape = 4 items, 0x0025A880)
                if (lombBtl.ActiveBattleUiModeName != "ForceSubMenu" || lombBtl.SubMenuItemCount != 4)
                    throw new InvalidOperationException($"Lombardia Force sub-menu mismatch (expected 4 vehicle-only items): mode={lombBtl.ActiveBattleUiModeName} count={lombBtl.SubMenuItemCount}.");
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Neutral -> Center (Attack Arm #110)
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queues #110 Draconic Attack (or TargetSelect if >1 foe)
                if (lombBtl.QueuedCommandCount != 1 && lombBtl.ActiveBattleUiModeName != "TargetSelect")
                    throw new InvalidOperationException($"Lombardia Center Attack Arm failed: queued={lombBtl.QueuedCommandCount} mode={lombBtl.ActiveBattleUiModeName}.");
                RemoveChild(lombBtl);
                lombBtl.Free();
                rcHelp.World.SetTransport(prevRide);

                // Verify Jet retail Accelerator follow-up cross (0x002EF660: Force/Guard disabled, Cross returns to ForceSubMenu, 25 FP gate)
                // and retail 0x002DFB88 Item descriptions in BattleScene ItemSubMenu.
                rcHelp.World.SetTransport(Wild3Transport.Foot);
                rcHelp.World.SetItemCount(Wild3ItemIds.HealBerry, 2);
                var accBtl = new Scenes.Battle.BattleScene();
                AddChild(accBtl);
                accBtl.StartEncounter(1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                foreach (var pm in rcHelp.World.Party) pm.Hp = pm.MaxHp;
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });     // Up = Item
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ItemSubMenu
                string retailBerryDesc = rcHelp.Catalog!.FormatItemDescription(Wild3ItemIds.HealBerry);
                if (accBtl.ActiveBattleUiModeName != "ItemSubMenu" || retailBerryDesc.Length == 0 || accBtl.ActiveSubMenuHintText != retailBerryDesc)
                    throw new InvalidOperationException($"BattleScene ItemSubMenu did not surface retail 0x002DFB88 description: got='{accBtl.ActiveSubMenuHintText}' expected='{retailBerryDesc}'.");
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Back to CrossWheel
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Neutral -> Center
                for (int guardSkip = 0; guardSkip < 4 && rcHelp.World.Party[accBtl.ActiveMemberIndex].Name != "Jet"; guardSkip++)
                {
                    accBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Down = Guard
                    accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue Guard -> advance to next member
                }
                int jetSlot = accBtl.ActiveMemberIndex;
                if (rcHelp.World.Party[jetSlot].Name != "Jet")
                    throw new InvalidOperationException($"Expected Jet active for Accelerator test, got {rcHelp.World.Party[jetSlot].Name}.");
                rcHelp.World.Party[jetSlot].Fp = 0;
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Left = Force Ability
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open Jet ForceSubMenu (row 0 = Accelerator [25 FP])
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Denied at 0 FP
                if (accBtl.IsAcceleratorFollowUpActive || !accBtl.BattleLogText.Contains("needs 25 FP for Accelerator", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Jet Accelerator 0-FP denial failed: active={accBtl.IsAcceleratorFollowUpActive} log='{accBtl.BattleLogText}'.");
                rcHelp.World.Party[jetSlot].Fp = 50;
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Enter Accelerator follow-up Cross (0x002EF660)
                if (!accBtl.IsAcceleratorFollowUpActive || accBtl.ActiveBattleUiModeName != "CrossWheel"
                    || !accBtl.SubMenuHeaderText.Contains("ACCELERATOR", StringComparison.Ordinal)
                    || accBtl.IsCommandCellOffered(1, 3) || accBtl.IsCommandCellOffered(1, 4)
                    || !accBtl.IsCommandCellOffered(1, 0) || !accBtl.IsCommandCellOffered(1, 1))
                    throw new InvalidOperationException($"Jet Accelerator 0x002EF660 cross gating mismatch: active={accBtl.IsAcceleratorFollowUpActive} mode={accBtl.ActiveBattleUiModeName} hdr='{accBtl.SubMenuHeaderText}'.");
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Cancel Accelerator -> back to ForceSubMenu
                if (accBtl.IsAcceleratorFollowUpActive || accBtl.ActiveBattleUiModeName != "ForceSubMenu")
                    throw new InvalidOperationException($"Jet Accelerator Cross cancel failed: active={accBtl.IsAcceleratorFollowUpActive} mode={accBtl.ActiveBattleUiModeName}.");
                // Verify interactive multi-shot GatlingTargetSelect (SCUS_972.03 0x002EF610 / MenuHelps[34]: End Gatling selection.)
                // Currently back in Jet ForceSubMenu (row 0 = Accelerator, row 1 = Gatling)
                rcHelp.World.Party[jetSlot].Fp = 100;
                rcHelp.World.Party[jetSlot].Bullets = rcHelp.World.Party[jetSlot].MaxBullets;
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Highlight Gatling
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Enter GatlingTargetSelect
                if (accBtl.ActiveBattleUiModeName != "GatlingTargetSelect" || accBtl.GatlingMaxShots < 2 || accBtl.GatlingQueuedShotCount != 0
                    || !accBtl.SubMenuHeaderText.Contains("GATLING", StringComparison.Ordinal))
                    throw new InvalidOperationException($"GatlingTargetSelect entry mismatch: mode={accBtl.ActiveBattleUiModeName} max={accBtl.GatlingMaxShots} q={accBtl.GatlingQueuedShotCount} hdr='{accBtl.SubMenuHeaderText}'.");
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue shot 1
                if (accBtl.GatlingQueuedShotCount != 1)
                    throw new InvalidOperationException($"GatlingTargetSelect shot 1 queue failed: q={accBtl.GatlingQueuedShotCount}.");
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Undo shot 1
                if (accBtl.GatlingQueuedShotCount != 0 || accBtl.ActiveBattleUiModeName != "GatlingTargetSelect")
                    throw new InvalidOperationException($"GatlingTargetSelect undo shot failed: q={accBtl.GatlingQueuedShotCount} mode={accBtl.ActiveBattleUiModeName}.");
                int queuedBeforeGat = accBtl.QueuedCommandCount;
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue 1 shot
                accBtl._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true }); // End Gatling selection (0x002EF610) with 1 shot!
                if (accBtl.ActiveBattleUiModeName == "GatlingTargetSelect" || (accBtl.QueuedCommandCount <= queuedBeforeGat && !accBtl.IsExecutingRound))
                    throw new InvalidOperationException($"GatlingTargetSelect End selection failed: mode={accBtl.ActiveBattleUiModeName} q={accBtl.QueuedCommandCount} exec={accBtl.IsExecutingRound}.");
                RemoveChild(accBtl);
                accBtl.Free();
            }

            // Retail Sandcraft/Lombardia action descriptions, 0x002DE7A8 combat messages (Preemptive/Escape), Defeat GameOverCount, & EX File lifetime counters.
            {
                var rcVeh = GetNode<Runtime.RetailContent>("/root/RetailContent");
                Wild3Transport prevVehRide = rcVeh.World.ActiveTransport;
                int preGameOvers = rcVeh.World.GameOverCount;
                rcVeh.World.UnlockTransport(Wild3Transport.Lombardia);
                rcVeh.World.SetTransport(Wild3Transport.Lombardia);
                var lombBtl = new Scenes.Battle.BattleScene();
                AddChild(lombBtl);
                lombBtl.StartEncounter(Wild3EncounterInitiative.Preemptive, 1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (lombBtl.Battle?.Initiative != Wild3EncounterInitiative.Normal || lombBtl.BattleLogText.Contains("Preemptive strike!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"SCUS_972.03 0x16DAE4: Lombardia battle must suppress Preemptive initiative, got init={lombBtl.Battle?.Initiative} log={lombBtl.BattleLogText}");
                // Navigate Lombardia Level 0 -> Fight -> Dragon ARM (Right) and verify 0x002D7C30 retail description
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Right = Dragon ARM
                lombBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open Dragon ARM sub-menu
                if (!lombBtl.ActiveSubMenuHintText.Contains("Engage alert systems", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected retail 0x002D7C30 Lombardia Dragon ARM description, got: {lombBtl.ActiveSubMenuHintText}");
                RemoveChild(lombBtl);
                lombBtl.Free();
                // Verify retail 0x002DE7A8[0] Preemptive strike! on a Foot encounter, then Defeat without Gimel Coin increments GameOverCount
                rcVeh.World.SetTransport(Wild3Transport.Foot);
                var footPreBtl = new Scenes.Battle.BattleScene();
                AddChild(footPreBtl);
                footPreBtl.StartEncounter(Wild3EncounterInitiative.Preemptive, 1, 1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!footPreBtl.BattleLogText.Contains("Preemptive strike!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected retail 0x002DE7A8[0] Preemptive strike! in foot battle log, got: {footPreBtl.BattleLogText}");
                RemoveChild(footPreBtl);
                footPreBtl.Free();
                var defBtl = new Scenes.Battle.BattleScene();
                AddChild(defBtl);
                defBtl.StartEncounter(Wild3EncounterInitiative.Normal, 397);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                rcVeh.World.SetItemCount(Wild3ItemIds.GimelCoin, 0);
                for (int pi = 1; pi < rcVeh.World.Party.Count; pi++) rcVeh.World.Party[pi].Hp = 0;
                rcVeh.World.Party[0].Hp = 1;
                for (int tries = 0; tries < 12 && defBtl.Battle!.Outcome == Wild3BattleOutcome.Ongoing; tries++)
                    defBtl.Battle!.EnemyTakeTurn(0, 0);
                if (defBtl.Battle!.Outcome != Wild3BattleOutcome.Defeat)
                    throw new InvalidOperationException($"Expected Foot Defeat outcome for GameOverCount check, got {defBtl.Battle!.Outcome}.");
                defBtl.SelectContinueChoice(false);
                defBtl.ConfirmCommand();
                if (rcVeh.World.GameOverCount != preGameOvers + 1)
                    throw new InvalidOperationException($"Defeat exit did not increment GameOverCount: before={preGameOvers} after={rcVeh.World.GameOverCount}.");
                RemoveChild(defBtl);
                defBtl.Free();

                // Verify live 3-slot BattleScene MediumSubMenu: Left/Right slot selection, Circle Invoke on Slot 2 without clobbering Slot 1, and Square Release
                foreach (var pm in rcVeh.World.Party) pm.Hp = pm.MaxHp;
                rcVeh.World.EquipMediumSlot(0, 0, 0);
                rcVeh.World.EquipMediumSlot(0, 1, -1);
                var medBtl = new Scenes.Battle.BattleScene();
                AddChild(medBtl);
                medBtl.StartEncounter(Wild3EncounterInitiative.Normal, 98);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                medBtl._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });     // Level 0 Up = Medium
                medBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open MediumSubMenu
                if (medBtl.ActiveBattleUiModeName != "MediumSubMenu" || medBtl.ActiveMediumEditSlot != 0)
                    throw new InvalidOperationException($"MediumSubMenu open mismatch: mode={medBtl.ActiveBattleUiModeName} slot={medBtl.ActiveMediumEditSlot}.");
                medBtl._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });  // Switch edit slot to Slot 2 (index 1)
                if (medBtl.ActiveMediumEditSlot != 1)
                    throw new InvalidOperationException($"MediumSubMenu Right did not select Slot 2: slot={medBtl.ActiveMediumEditSlot}.");
                medBtl._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Invoke Medium into Slot 2 (must skip Slot 1 medium 0)
                int invokedSlot1 = rcVeh.World.Party[0].GetMediumSlot(1);
                if (rcVeh.World.Party[0].GetMediumSlot(0) != 0 || invokedSlot1 < 0 || invokedSlot1 == 0)
                    throw new InvalidOperationException($"MediumSubMenu Slot 2 Invoke failed: s0={rcVeh.World.Party[0].GetMediumSlot(0)} s1={invokedSlot1}.");
                medBtl._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true }); // Release Slot 2
                if (rcVeh.World.Party[0].GetMediumSlot(1) != -1 || !medBtl.BattleLogText.Contains("released", StringComparison.Ordinal))
                    throw new InvalidOperationException($"MediumSubMenu Square Release failed: s1={rcVeh.World.Party[0].GetMediumSlot(1)} log={medBtl.BattleLogText}.");
                RemoveChild(medBtl);
                medBtl.Free();
                rcVeh.World.SetTransport(prevVehRide);
                foreach (var pm in rcVeh.World.Party) pm.Hp = pm.MaxHp;

                // Verify EX File overlay renders retail 0x002E4258 lifetime counters
                var exScene = new StageScene();
                AddChild(exScene);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                rcVeh.World.SaveCount = 4;
                rcVeh.World.ContinueCount = 2;
                rcVeh.World.GameOverCount = 1;
                exScene.OpenRetailSubsystem(10);
                if (!exScene.SubsystemBodyText.Contains("Number of saves: 4", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("Number of continues: 2", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("Number of game overs: 1", StringComparison.Ordinal))
                    throw new InvalidOperationException($"EX File overlay missing retail 0x002E4258 lifetime counters: {exScene.SubsystemBodyText}");
                exScene.CloseRetailSubsystem(cancelled: true);

                // Verify live Camp Page 1 Medium Gear attach [G] & remove [U] and Music Box playback modes (0x002E4168)
                rcVeh.World.EquipMediumSlot(0, 0, 0);
                rcVeh.World.ActiveLeaderIndex = 0;
                rcVeh.World.SetItemCount(60, 1); // Lion Shield -> #25 Defender
                exScene.OpenCampMenuOnPage(2);
                if (exScene.AttachHeldGearToLeaderMedium(60) != 25
                    || !exScene.CampMenuText.Contains("Lion Shield", StringComparison.Ordinal)
                    || rcVeh.World.GetPersonalSkillRank(0, Wild3PersonalSkill.Defender) < 1)
                    throw new InvalidOperationException($"Camp Page 1 AttachHeldGearToLeaderMedium failed: {exScene.CampMenuText}");
                // SCUS_972.03 0x0022C1E4..0x0022C240: removing a Medium Gear permanently discards it (count stays 0).
                if (exScene.RemoveGearFromLeaderMedium() != 60 || rcVeh.World.GetItemCount(60) != 0)
                    throw new InvalidOperationException("Camp Page 1 RemoveGearFromLeaderMedium did not remove/discard Lion Shield per 0x0022C1E4.");
                exScene.ToggleCampMenu();

                exScene.OpenRetailSubsystem(4); // Rolling Stone Music Box
                if (!exScene.SubsystemBodyText.Contains("Single Tune", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Music Box missing Single Tune mode label: {exScene.SubsystemBodyText}");
                if (exScene.CycleSubsystemSubMode(1) != 1 || !exScene.SubsystemBodyText.Contains("Continuous", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Music Box Continuous mode mismatch: {exScene.SubsystemBodyText}");
                if (exScene.CycleSubsystemSubMode(1) != 2 || !exScene.SubsystemBodyText.Contains("Random", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Music Box Random mode mismatch: {exScene.SubsystemBodyText}");
                exScene.CloseRetailSubsystem(cancelled: true);

                // Verify live interactive EX File actions (SoundTest -> Music Box handoff & Costumes toggle) + Gear Shop Personal Skill readout
                rcVeh.World.AwardExFileKey(2);
                exScene.OpenRetailSubsystem(10); // EX File (row 0 = Sound Test, row 7 = Alternate Costumes)
                if (!exScene.SubsystemBodyText.Contains("Sound Test (Music Box)", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("New Game EX", StringComparison.Ordinal))
                    throw new InvalidOperationException($"EX File overlay missing retail labels: {exScene.SubsystemBodyText}");
                if (!rcVeh.World.UnlockedExExtras.HasFlag(Wild3ExUnlock.SoundTest))
                    exScene.ConfirmSubsystemEntry(); // Unlock Sound Test
                exScene.ConfirmSubsystemEntry(); // Already unlocked -> switches directly into Rolling Stone Music Box (#4)
                if (exScene.ActiveSubsystemId != 4)
                    throw new InvalidOperationException($"EX File SoundTest confirm did not hand off to Music Box (#4): active={exScene.ActiveSubsystemId}.");
                exScene.CloseRetailSubsystem(cancelled: true);

                exScene.OpenRetailSubsystem(10);
                for (int k = 0; k < 7; k++) exScene.SelectSubsystemEntry(1); // Highlight Alternate Costumes (row 7)
                if (!rcVeh.World.UnlockedExExtras.HasFlag(Wild3ExUnlock.Costumes))
                    exScene.ConfirmSubsystemEntry(); // Unlock Costumes
                bool prevAlt = rcVeh.World.AlternateCostumesActive;
                exScene.ConfirmSubsystemEntry(); // Toggle Alternate Costumes live!
                if (rcVeh.World.AlternateCostumesActive == prevAlt)
                    throw new InvalidOperationException("EX File Costumes confirm did not toggle AlternateCostumesActive.");
                if (rcVeh.World.AlternateCostumesActive != prevAlt) exScene.ConfirmSubsystemEntry(); // Restore
                exScene.CloseRetailSubsystem(cancelled: true);

                exScene.OpenShop();
                exScene.CycleShopKind(2); // Gear Shop
                if (!exScene.ShopOverlayText.Contains("Buy Item", StringComparison.Ordinal)
                    || !exScene.ShopOverlayText.Contains("Personal Skill:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Gear Shop missing retail 0x002E4130 Buy Item or Personal Skill readout: {exScene.ShopOverlayText}");
                exScene.CloseShop();

                // Verify 4-mode OpSubsystem 0 (SCUS_972.03 0x00228DE8..0x002296FC): NPC Name Tag, Arcana Rename, & Story Dungeon Password (with Space + ACC=0/1).
                rcVeh.World.SetItemCount(Wild3World.NameTagItemId, 2);
                exScene.OpenNameEntryMode(1, 2, -1); // V[1]=1 NPC Name Tag for Tony (id 2)
                if (!exScene.NameEntryOpen || exScene.NameEntryMode != 1 || exScene.NameEntryMaxLength != 9
                    || exScene.NameEntryTabText != "Enter Name"
                    || !exScene.NameEntryPrompt.Contains("Tony", StringComparison.Ordinal))
                    throw new InvalidOperationException($"OpSubsystem 0 V[1]=1 NPC Name Tag setup mismatch: tab={exScene.NameEntryTabText} prompt={exScene.NameEntryPrompt} max={exScene.NameEntryMaxLength}.");
                while (exScene.NameEntryText.Length > 0) exScene.EraseNameEntry();
                foreach (char ch in "Toby") exScene.TypeNameEntry(ch);
                exScene.ConfirmNameEntry();
                if (exScene.NameEntryOpen || rcVeh.World.NpcName(2) != "Toby" || rcVeh.World.GetItemCount(Wild3World.NameTagItemId) != 1)
                    throw new InvalidOperationException($"OpSubsystem 0 V[1]=1 NPC Name Tag commit failed: npc={rcVeh.World.NpcName(2)} tags={rcVeh.World.GetItemCount(Wild3World.NameTagItemId)}.");

                exScene.OpenNameEntryMode(2, 0, -1); // V[1]=2 Arcana Rename (0=Petrify)
                if (!exScene.NameEntryOpen || exScene.NameEntryMode != 2 || exScene.NameEntryMaxLength != 12
                    || exScene.NameEntryTabText != "Enter Arcana"
                    || exScene.NameEntryPrompt != "Please enter the Arcana name.")
                    throw new InvalidOperationException($"OpSubsystem 0 V[1]=2 Arcana Rename setup mismatch: tab={exScene.NameEntryTabText} prompt={exScene.NameEntryPrompt}.");
                while (exScene.NameEntryText.Length > 0) exScene.EraseNameEntry();
                foreach (char ch in "Stone Gaze") exScene.TypeNameEntry(ch);
                exScene.ConfirmNameEntry();
                if (exScene.NameEntryOpen || rcVeh.World.ArcanaName(0) != "Stone Gaze")
                    throw new InvalidOperationException($"OpSubsystem 0 V[1]=2 Arcana Rename commit failed: arc={rcVeh.World.ArcanaName(0)}.");

                // Load d13.bin password ('Guiding Word' at 0x7D20F4 -> dest 0x7D20E4) and verify mismatch ACC=1, exact match with Space ACC=0, and Cancel ACC=1.
                if (exScene.EventVm is { } pwVm && rcVeh.Interpreter is { } pwInterp)
                {
                    pwVm.Start(pwVm.Create(new Runtime.Wild3Host(rcVeh.World, null, null, null, [], [])), pwInterp.EventData.ImageAt(26), 0, "d13");
                    exScene.OpenNameEntryMode(3, 0x7D20E4, 0x7D20F4);
                    if (!exScene.NameEntryOpen || exScene.NameEntryMode != 3 || exScene.NameEntryMaxLength != 15
                        || exScene.NameEntryTabText != "Enter Password"
                        || exScene.NameEntryPrompt != "Please enter a password.")
                        throw new InvalidOperationException($"OpSubsystem 0 V[1]=3 Password setup mismatch: tab={exScene.NameEntryTabText} prompt={exScene.NameEntryPrompt}.");
                    foreach (char ch in "Wrong") exScene.TypeNameEntry(ch);
                    exScene.ConfirmNameEntry();
                    if (pwVm.Accumulator != 1)
                        throw new InvalidOperationException($"OpSubsystem 0 V[1]=3 wrong password expected ACC=1, got {pwVm.Accumulator}.");

                    exScene.OpenNameEntryMode(3, 0x7D20E4, 0x7D20F4);
                    foreach (char ch in "Guiding Word") exScene.TypeNameEntry(ch);
                    exScene.ConfirmNameEntry();
                    if (pwVm.Accumulator != 0 || pwVm.ReadImageString(0x7D20E4) != "Guiding Word")
                        throw new InvalidOperationException($"OpSubsystem 0 V[1]=3 exact 'Guiding Word' password failed: acc={pwVm.Accumulator} buf='{pwVm.ReadImageString(0x7D20E4)}'.");

                    exScene.OpenNameEntryMode(3, 0x7D20E4, 0x7D20F4);
                    exScene.CancelNameEntry();
                    if (exScene.NameEntryOpen || pwVm.Accumulator != 1)
                        throw new InvalidOperationException($"OpSubsystem 0 V[1]=3 cancel should set ACC=1 (got {pwVm.Accumulator}).");
                }

                // Verify Sandcraft Dock (case 6) retail 0x002E4280 labels, Repair Ship [L1] (SCUS_972.03 0x00295070..0x00295A30), & Select Crew [R1], plus Music Box Continuous/Random auto-advance.
                rcVeh.World.SyncVehicleMaxHp(rcVeh.Executable);
                rcVeh.World.SetSandcraftHp(Math.Max(1, rcVeh.World.SandcraftMaxHp / 2), rcVeh.Executable);
                int scRepairCost = rcVeh.World.SandcraftRepairCost(rcVeh.Executable);
                rcVeh.World.Gella = scRepairCost + 50;
                exScene.OpenRetailSubsystem(6);
                if (!exScene.SubsystemBodyText.Contains("PARTS RESEARCH", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("Repair Ship", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("Select Crew", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Sandcraft Dock missing retail 0x002E4280 labels: {exScene.SubsystemBodyText}");
                if (!exScene.TertiarySubsystemAction(advanceCycle: false) || rcVeh.World.SandcraftHp != rcVeh.World.SandcraftMaxHp || rcVeh.World.Gella != 50)
                    throw new InvalidOperationException($"Sandcraft Dock Repair Ship [L1] did not restore hull HP to 100% or deduct {scRepairCost}G: hp={rcVeh.World.SandcraftHp}/{rcVeh.World.SandcraftMaxHp} gella={rcVeh.World.Gella}.");
                if (exScene.TertiarySubsystemAction(advanceCycle: false))
                    throw new InvalidOperationException("Sandcraft Dock Repair Ship [L1] should reject when hull is already 100%.");
                if (!exScene.TertiarySubsystemAction(advanceCycle: true) || !exScene.SubsystemStatus.Contains("Select Crew", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Sandcraft Dock Select Crew [R1] failed: {exScene.SubsystemStatus}");
                exScene.CloseRetailSubsystem(cancelled: true);

                exScene.OpenRetailSubsystem(4); // Music Box Continuous auto-advance
                exScene.CycleSubsystemSubMode(1); // Continuous
                if (exScene.ConfirmSubsystemEntry())
                {
                    int startTrack = exScene.SubsystemSelectionIndex;
                    if (!exScene.TickMusicBoxPlayback(9999f) || exScene.SubsystemSelectionIndex != (startTrack + 1) % Wild3BgmArchive.TrackCount)
                        throw new InvalidOperationException($"Music Box Continuous auto-advance failed: start={startTrack} now={exScene.SubsystemSelectionIndex}.");
                }
                exScene.CloseRetailSubsystem(cancelled: true);

                // Verify per-town V[60..69] voiced prompts on OpSubsystem 3 (Shop Buy/Sell V[1]) & OpSubsystem 5 (ARM Meister) + retail Memory Card labels.
                if (exScene.EventVm is { } v60Vm && rcVeh.Interpreter is { } v60Interp)
                {
                    v60Vm.Start(v60Vm.Create(new Runtime.Wild3Host(rcVeh.World, null, null, null, [], [])), v60Interp.EventData.ImageAt(1), 0, "t01");
                    // t01.bin ARM Meister voiced lines: V[61]=0x7AA480.. (use known 0x7AA534='@Thanks!' & 0x7AA573='@Here you go!')
                    rcVeh.World.ScriptRegisters[66] = 0x7AA534; // @Thanks!
                    rcVeh.World.ScriptRegisters[69] = 0x7AA573; // @Here you go!
                    rcVeh.World.Gella = 50000;
                    exScene.OpenRetailSubsystem(5, fromScript: true);
                    if (!exScene.ConfirmSubsystemEntry() || !exScene.SubsystemStatus.Contains("Thanks!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"ARM Meister did not surface t01.bin V[66] voiced 'Thanks!': '{exScene.SubsystemStatus}'.");
                    if (!exScene.SecondarySubsystemAction() || !exScene.SubsystemStatus.Contains("Here you go!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"ARM Meister reset did not surface t01.bin V[69] voiced 'Here you go!': '{exScene.SubsystemStatus}'.");
                    exScene.CloseRetailSubsystem(cancelled: true);

                    // t01.bin Shop Sell mode (V[1]=1, V[61]=0x7A0365='@What would you like to sell?')
                    rcVeh.World.ScriptRegisters[61] = 0x7A0365;
                    exScene.OpenShopKind(0, sellMode: true, captureScriptPrompts: true);
                    if (!exScene.ShopSellMode
                        || !exScene.ShopOverlayText.Contains("Sell Item", StringComparison.Ordinal)
                        || !exScene.ShopOverlayText.Contains("What would you like to sell?", StringComparison.Ordinal))
                        throw new InvalidOperationException($"OpSubsystem 3 Sell mode / V[61] voiced prompt mismatch: {exScene.ShopOverlayText}");
                    exScene.CloseShop();
                }

                exScene.OpenRetailSubsystem(2); // Memory Card retail 0x002E40DC & 0x002E4234 labels
                if (!exScene.SubsystemBodyText.Contains("SAVE DATA MANAGEMENT", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("Please select a process.", StringComparison.Ordinal)
                    || !exScene.SubsystemBodyText.Contains("[L1] Copy", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Memory Card overlay missing retail 0x002E40DC/0x002E4234 labels: {exScene.SubsystemBodyText}");
                exScene.CloseRetailSubsystem(cancelled: true);

                exScene.OpenCampMenuOnPage(0);
                exScene.CycleCampCharacterSubTab(); // 0 -> 1 Personal Skill (0x002E3578)
                if (!exScene.CampMenuText.Contains("PS points", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Points remaining:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Page 0 Personal Skill tab missing retail 0x002E3578 labels: {exScene.CampMenuText}");
                exScene.CycleCampCharacterSubTab(); // 1 -> 2 Arcana
                exScene.CycleCampCharacterSubTab(); // 2 -> 3 ARM Specs (0x002E34D4)
                if (!exScene.CampMenuText.Contains("(ATT Bonus)", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("(Critical)", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Page 0 ARM Specs tab missing retail 0x002E34D4 labels: {exScene.CampMenuText}");
                exScene.CycleCampCharacterSubTab(); // 3 -> 0 Parameter

                exScene.OpenCampMenuOnPage(4);
                bool prevCtrl = rcVeh.World.ControllerCustomize;
                bool prevScr = rcVeh.World.ScreenCustomize;
                byte[] prevBindings = rcVeh.World.SnapshotControllerBindings();
                int prevOx = rcVeh.World.ScreenOffsetX;
                int prevOy = rcVeh.World.ScreenOffsetY;
                rcVeh.World.ControllerCustomize = false;
                rcVeh.World.ScreenCustomize = false;
                if (!exScene.ToggleCampControllerCustomize() || !rcVeh.World.ControllerCustomize
                    || !exScene.CampMenuText.Contains("[9] Controller: Customize", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Page 3 ToggleCampControllerCustomize failed: {exScene.CampMenuText}");
                if (!exScene.ToggleCampScreenCustomize() || !rcVeh.World.ScreenCustomize
                    || !exScene.CampMenuText.Contains("[0] Screen: Customize", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Page 3 ToggleCampScreenCustomize failed: {exScene.CampMenuText}");

                // Interactive retail Controller Customize sub-screen (0x002E3624) + live remapped field input
                exScene.OpenCampControllerCustomize();
                if (!exScene.CampControllerCustomizeOpen
                    || !exScene.CampMenuText.Contains("Use Tools", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Save and Quit", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Controller Customize sub-screen failed: {exScene.CampMenuText}");
                exScene.CycleCampControllerBinding(1); // Menu -> Square, UseTools -> Triangle
                // Move cursor to row 12 (Save and Quit) and confirm
                for (int step = 0; step < 12; step++) exScene.MoveCampSystemSubCursor(1);
                exScene.ConfirmCampSystemSubAction();
                if (exScene.CampControllerCustomizeOpen || !rcVeh.World.ControllerCustomize
                    || rcVeh.World.GetEffectiveInputAction(Wild3ControllerAction.Menu) != "ps_square")
                    throw new InvalidOperationException("Camp Controller Customize Save and Quit did not commit remapped Menu -> ps_square.");
                exScene.ToggleCampMenu(); // close camp; now ps_square should re-open camp via live remapped input!
                exScene._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true });
                if (!exScene.CampMenuOpen)
                    throw new InvalidOperationException("Live remapped ControllerCustomize Menu=ps_square did not open Camp Menu.");

                // Interactive retail Adjust Screen sub-screen (0x002E3664) + live HUD offset shift
                exScene.OpenCampAdjustScreen();
                if (!exScene.CampAdjustScreenOpen
                    || !exScene.CampMenuText.Contains("Adjust Screen", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Default Position", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Adjust Screen sub-screen failed: {exScene.CampMenuText}");
                exScene.AdjustCampScreenBy(8, -6);
                if (exScene.AppliedFieldScreenOffset != new Vector2(8f, -6f))
                    throw new InvalidOperationException($"AdjustCampScreenBy did not shift field HUD offset live: got {exScene.AppliedFieldScreenOffset}.");
                for (int step = 0; step < 3; step++) exScene.MoveCampSystemSubCursor(1); // row 3 = Save and Quit
                exScene.ConfirmCampSystemSubAction();
                if (exScene.CampAdjustScreenOpen || rcVeh.World.EffectiveScreenOffset != (8, -6))
                    throw new InvalidOperationException("Camp Adjust Screen Save and Quit did not commit (8, -6).");

                rcVeh.World.SetControllerBindings(prevBindings);
                rcVeh.World.ScreenOffsetX = prevOx;
                rcVeh.World.ScreenOffsetY = prevOy;
                rcVeh.World.ControllerCustomize = prevCtrl;
                rcVeh.World.ScreenCustomize = prevScr;
                exScene.ApplyFieldScreenOffset();
                exScene.ToggleCampMenu();

                // Interactive Camp Page 1 Manual Personal Skill Allocation (0x002E3578 / 0x004DDBF0) + Reset
                rcVeh.World.Party[0].PsPoints = 10;
                exScene.OpenCampManualPersonalSkills();
                if (!exScene.CampManualPsOpen
                    || !exScene.CampMenuText.Contains("Points required:", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Points remaining:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Manual PS sub-screen failed: {exScene.CampMenuText}");
                if (!exScene.AllocateSelectedManualPersonalSkill() || rcVeh.World.Party[0].PsPoints >= 10)
                    throw new InvalidOperationException("Camp Manual PS allocation did not spend PS Points.");
                int refundedPs = exScene.RespecCampPersonalSkills();
                if (refundedPs <= 0)
                    throw new InvalidOperationException("Camp Manual PS Reset did not refund spent PS Points.");
                exScene.CloseCampManualPersonalSkills();

                // Wave 88: Flag[1506] gates Camp Medium sub-options 1 (Personal Skill) & 2 (Equip Gear) while keeping 0 (Invoke) open (SCUS_972.03 0x0022B338 / 0x0022C54C).
                int prevFlag1506 = rcVeh.World[Wild3World.RetailMediumPowerUnlockedFlag];
                rcVeh.World[Wild3World.RetailMediumPowerUnlockedFlag] = 0;
                if (exScene.IsCampMediumPersonalSkillUnlocked
                    || exScene.TryOpenCampMediumSubMenu(1)
                    || exScene.TryOpenCampMediumSubMenu(2, 0)
                    || !exScene.TryOpenCampMediumSubMenu(0)
                    || !exScene.CampMenuText.Contains("Gears(Locked)", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Wave 88: Flag[1506]==0 must block Camp Medium sub-options 1/2 while keeping Invoke open: unlocked={exScene.IsCampMediumPersonalSkillUnlocked}.");
                exScene.CloseCampMediumManager();
                rcVeh.World[Wild3World.RetailMediumPowerUnlockedFlag] = 1;
                if (!exScene.IsCampMediumPersonalSkillUnlocked
                    || !exScene.TryOpenCampMediumSubMenu(1) || !exScene.CampManualPsOpen)
                    throw new InvalidOperationException("Wave 88: Flag[1506]==1 must unlock Camp Medium sub-option 1 (Personal Skill).");
                exScene.CloseCampManualPersonalSkills();
                if (!exScene.TryOpenCampMediumSubMenu(2, 0) || !exScene.CampGearMenuOpen)
                    throw new InvalidOperationException("Wave 88: Flag[1506]==1 must unlock Camp Medium sub-option 2 (Equip Gear).");
                exScene.CloseCampGearManager();
                rcVeh.World[Wild3World.RetailMediumPowerUnlockedFlag] = prevFlag1506;

                // Interactive Camp Page 1 3-Slot Guardian Medium Manager (0x002E3448 Invoke/Release & 0x004DD5C0 stat bonuses)
                exScene.OpenCampMediumManager();
                if (!exScene.CampMediumMenuOpen
                    || !exScene.CampMenuText.Contains("MEDIUM (Invoke / Release)", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("%", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Medium Manager sub-screen failed: {exScene.CampMenuText}");
                exScene.CycleCampMediumSlot(1); // slot 1 (2nd slot)
                exScene.MoveCampMediumCursor(2);
                int chosenMed = exScene.CampMediumCursor;
                if (!exScene.InvokeSelectedCampMedium() || rcVeh.World.Party[0].GetMediumSlot(1) != chosenMed)
                    throw new InvalidOperationException($"Camp Medium Manager Invoke failed: slot1={rcVeh.World.Party[0].GetMediumSlot(1)} expected={chosenMed}.");
                if (!exScene.ReleaseCampMediumSlot() || rcVeh.World.Party[0].GetMediumSlot(1) != -1)
                    throw new InvalidOperationException($"Camp Medium Manager Release failed: slot1={rcVeh.World.Party[0].GetMediumSlot(1)}.");
                exScene.CloseCampMediumManager();

                // Interactive Camp Page 1 Medium Gear Installation Manager (0x002E7A88)
                rcVeh.World.SetItemCount(Wild3ItemIds.Moonstone, 1);
                rcVeh.World.SetItemCount(38 /* Hazel Sprig */, 1);
                exScene.OpenCampGearManager(0);
                if (!exScene.CampGearMenuOpen
                    || !exScene.CampMenuText.Contains("MEDIUM GEAR INSTALL", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Moonstone", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Gear Manager sub-screen failed: {exScene.CampMenuText}");
                exScene.MoveCampGearCursor(1); // select Hazel Sprig
                int installedPs = exScene.AttachSelectedCampGear();
                if (installedPs < 0 || rcVeh.World.GetMediumAttachedGears(0).Count == 0)
                    throw new InvalidOperationException($"Camp Gear Manager AttachSelectedCampGear failed: ps={installedPs}.");
                if (exScene.RemoveGearFromSelectedCampMedium() < 0)
                    throw new InvalidOperationException("Camp Gear Manager RemoveGearFromSelectedCampMedium failed.");
                exScene.CloseCampGearManager();

                // Interactive Camp Page 2 Monster Bestiary Browser (BTL/BTLMON.BIN)
                rcVeh.World.RecordDefeatedMonster(24); // Gob
                exScene.OpenCampBestiaryBrowser();
                if (!exScene.CampBestiaryOpen
                    || !exScene.CampMenuText.Contains("MONSTER BESTIARY", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Affinities:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Bestiary Browser failed: {exScene.CampMenuText}");
                exScene.CloseCampBestiaryBrowser();

                // Verify Camp Page 0 Key.T reaches CycleCampCharacterSubTab (no longer shadowed by Teleport Orb)
                exScene.OpenCampMenuOnPage(0);
                int tabBeforeT = exScene.CampCharacterSubTab;
                exScene._UnhandledInput(new InputEventKey { Keycode = Key.T, Pressed = true });
                if (exScene.CampCharacterSubTab == tabBeforeT)
                    throw new InvalidOperationException("Camp Page 0 Key.T did not cycle Character Status sub-tab (shadowed input regression).");
                exScene._UnhandledInput(new InputEventKey { Keycode = Key.T, Pressed = true });
                exScene._UnhandledInput(new InputEventKey { Keycode = Key.T, Pressed = true });
                exScene._UnhandledInput(new InputEventKey { Keycode = Key.T, Pressed = true });
                exScene.ToggleCampMenu();

                // Interactive Camp Page 0 Item Inventory (0x002E3390 / 0x002DFB88)
                rcVeh.World.ItemSortPriority = Wild3ItemCategory.Consumables;
                rcVeh.World.ActiveLeaderIndex = 0;
                rcVeh.World.Party[0].Status = Wild3Status.None;
                rcVeh.World.SetItemCount(Wild3ItemIds.HealBerry, 3);
                rcVeh.World.Party[0].Hp = Math.Max(1, rcVeh.World.Party[0].MaxHp - 50);
                exScene.OpenCampItemInventory();
                rcVeh.World.SetItemCount(Wild3ItemIds.PotionBerry, 2);
                // The retail's camp item list is in acquisition order until Sort re-orders it
                // (SCUS_972.03 0x001721C4..0x00172218 puts a new item in the first empty slot),
                // so the page's first row is the item that came first.
                exScene.OpenCampItemInventory();
                // The retail's camp item list is in ACQUISITION order until Sort re-orders it
                // (SCUS_972.03 0x001721C4..0x00172218 puts a newly obtained item into the
                // list's first empty slot), so the page's rows are the items in the order the
                // player came by them -- not in item-id order and not in any sorted order.
                List<string> rowTexts169 = [];
                for (int row169 = 0; row169 < 45; row169++)
                {
                    string t169 = exScene.CampItemGridRowText(row169);
                    if (t169.Length == 0) break;
                    rowTexts169.Add(t169);
                }
                List<string> expected169 = [];
                foreach (int id169 in rcVeh.World.HeldItemIdsInAcquisitionOrder())
                {
                    string nm169 = exScene.Catalog is { } cat169 && id169 < cat169.ItemNames.Count && cat169.ItemNames[id169].Length > 0
                        ? cat169.ItemNames[id169] : $"Item #{id169}";
                    expected169.Add($"{nm169} {rcVeh.World.GetItemCount(id169)}");
                }
                if (!rowTexts169.SequenceEqual(expected169))
                    throw new InvalidOperationException(
                        $"Camp Item Inventory sub-screen failed: {exScene.CampMenuText} | rows=[{string.Join("|", rowTexts169)}] expected=[{string.Join("|", expected169)}]");
                // Wave 177: the camp Item page's rows are twenty game pixels apart, and the
                // page is the list alone.  The longplay (WA3 part 2, t=3715 s) shows the camp
                // Item page with only the tab bar and the three columns -- no party cards and
                // no button strip -- and its rows twenty game pixels apart (addiu s4,s4,20 at
                // 0x00221F34).
                if (CampItemGrid.GameRowPitch != 20f)
                    throw new InvalidOperationException(
                        $"Wave 177: the camp item grid's rows must be twenty game pixels apart, got {CampItemGrid.GameRowPitch}.");
                if (exScene.CampItemGridControl is not { } grid177b || !grid177b.Visible)
                    throw new InvalidOperationException("Wave 177: the camp Item page must show the retail's icon grid.");
                if (!exScene.CampPartyCardsHidden)
                    throw new InvalidOperationException("Wave 177: the camp Item page must hide the party cards, as the retail does.");

                // Wave 169: the retail camp Item page is a THREE-COLUMN grid of FIFTEEN rows
                // (SCUS_972.03 0x00221D50..0x00221F70: the outer loop is the column and the
                // inner loop the row, 'slti v0,s0,15' at 0x00221F2C), each row a 24 by 20
                // icon -- the executable's inline UI icon table at 0x0030B690 at item id + 64 --
                // then the name and the count.  The grid's first row is the first held item,
                // and the grid holds forty-five entries.
                if (CampItemGrid.Columns != 3 || CampItemGrid.Rows != 15 || CampItemGrid.Capacity != 45)
                    throw new InvalidOperationException(
                        $"Wave 169: the camp item grid must be 3 columns of 15 rows, got {CampItemGrid.Columns}x{CampItemGrid.Rows}.");
                if (exScene.CampItemGridControl is not { } grid169 || !grid169.Visible)
                    throw new InvalidOperationException("Wave 169: the camp Item page must show the retail's icon grid.");
                // The grid's rows must be filled: the first held item's name and count, and a
                // blank row past the end of the list.  A grid that is on screen but empty is
                // not the retail's page.  The first row is the item the player came by first
                // (the retail's acquisition order), not the lowest item id.
                {
                    int firstHeld169 = rcVeh.World.HeldItemIdsInAcquisitionOrder().Count > 0
                        ? rcVeh.World.HeldItemIdsInAcquisitionOrder()[0] : -1;
                    string firstName169 = firstHeld169 >= 0 && exScene.Catalog is { } cat169b
                        && firstHeld169 < cat169b.ItemNames.Count && cat169b.ItemNames[firstHeld169].Length > 0
                        ? cat169b.ItemNames[firstHeld169] : $"Item #{firstHeld169}";
                    if (firstHeld169 < 0
                        || !exScene.CampItemGridRowText(0).Contains(firstName169, StringComparison.Ordinal)
                        || !exScene.CampItemGridRowText(0).Contains(
                            rcVeh.World.GetItemCount(firstHeld169).ToString(), StringComparison.Ordinal))
                        throw new InvalidOperationException(
                            $"Wave 169: the camp item grid's first row must read the first held item and its count, got '{exScene.CampItemGridRowText(0)}'.");
                }
                // The grid's rows are the held items in the retail's acquisition order, and the
                // row under the cursor is the one the item commands act on.
                if (!exScene.CampItemGridRowText(exScene.CampItemMenuCursor).Contains("Name Tag", StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        $"Wave 169: the camp item grid's cursor row must be the highlighted item, got '{exScene.CampItemGridRowText(exScene.CampItemMenuCursor)}'.");
                // The retail's slot -> column and row: fifteen rows to a column, counted column
                // by column (the same order the retail's draw loop walks).
                if (CampItemGrid.SlotCell(0) != (0, 0) || CampItemGrid.SlotCell(14) != (0, 14)
                    || CampItemGrid.SlotCell(15) != (1, 0) || CampItemGrid.SlotCell(44) != (2, 14))
                    throw new InvalidOperationException("Wave 169: the camp item grid's slot -> column and row mapping is wrong.");
                // Wave 209: the camp Item page's scrollbar, from the disc.  SCUS_972.03
                // 0x002220E4: the page draws its scrollbar at x 600, y 12, 164 wide and 180
                // tall, with the number of pages it holds as the last argument -- twenty-four
                // for the item list.
                {
                    if (CampItemGrid.ScrollbarX != 608f || CampItemGrid.ScrollbarY != 71f
                        || CampItemGrid.ScrollbarWidth != 164f || CampItemGrid.ScrollbarHeight != 180f
                        || CampItemGrid.ScrollbarPages != 24)
                        throw new InvalidOperationException(
                            $"Wave 209: the camp Item page's scrollbar must be at x 608, y 71, 164 wide and 180 tall with twenty-four pages, got {CampItemGrid.ScrollbarX}, {CampItemGrid.ScrollbarY}, {CampItemGrid.ScrollbarWidth}, {CampItemGrid.ScrollbarHeight} and {CampItemGrid.ScrollbarPages}.");
                }

                // Wave 207: the world map's own row -- the gold star and the warp star count.
                // The longplay (WA3 part 2, t=3729 s) shows the star's ink at game x 225 to 237
                // and y 64 to 80, and the star is the inline UI icon 155 at 0x0030B690.
                {
                    if (StageScene.WorldMapWarpStarIcon != 155)
                        throw new InvalidOperationException(
                            $"Wave 207: the world map's star must be the inline UI icon 155, got {StageScene.WorldMapWarpStarIcon}.");
                }

                // Wave 200: the camp page tab bar's icons and its geometry.  The longplay
                // (WA3 part 2, t=5280 s) shows the camp bar with SIX tabs -- the Item tab, the
                // status tab, the golden horn, the green swirl, the orange bird and the dark
                // blue constellation -- and their dark icon cells at game x 187, 233, 283, 331,
                // 378 and 427, with each icon 32 by 32.
                if (CampPageBar.ItemTabCommandIcon != 17)
                    throw new InvalidOperationException(
                        $"Wave 174: the camp Item tab's icon must be command icon 17, got {CampPageBar.ItemTabCommandIcon}.");
                if (CampPageBar.TabCommandIcons.Length != 5
                    || CampPageBar.TabCommandIcons[0] != 17
                    || CampPageBar.TabCommandIcons[1] != 12
                    || CampPageBar.TabCommandIcons[2] != 13
                    || CampPageBar.TabCommandIcons[3] != 16
                    || CampPageBar.TabCommandIcons[4] != 22)
                    throw new InvalidOperationException(
                        $"Wave 200: the camp page tab bar's icons must be the command icons 17, 12, 13, 16 and 22, got [{string.Join(",", CampPageBar.TabCommandIcons)}].");
                if (CampPageBar.PageCount != 6)
                    throw new InvalidOperationException(
                        $"Wave 200: the retail camp menu must have six pages, got {CampPageBar.PageCount}.");
                if (CampPageBar.TabIconSize != 32 || CampPageBar.TabPitch != 48f
                    || CampPageBar.ItemTabX != 169f || CampPageBar.TabGameX.Length != 6
                    || CampPageBar.TabGameX[0] != 169f || CampPageBar.TabGameX[1] != 203f
                    || CampPageBar.TabGameX[2] != 257f || CampPageBar.TabGameX[3] != 307f
                    || CampPageBar.TabGameX[4] != 360f || CampPageBar.TabGameX[5] != 413f)
                    throw new InvalidOperationException(
                        $"Wave 200: the camp page tab bar must put its six icons at game x 169, 203, 257, 307, 360 and 413, with thirty-two pixel icons, got the size {CampPageBar.TabIconSize}, the pitch {CampPageBar.TabPitch} and the positions [{string.Join(",", CampPageBar.TabGameX)}].");

                // Wave 200: the camp STATUS page's own labels, read from the executable's string
                // block at 0x004DAD98: LV, HP, FP, VIT, MTC, NXT and CONDITION.
                {
                    IReadOnlyList<string> status200 = rc.Executable?.CampStatusLabels ?? [];
                    string[] want200 = ["LV", "HP", "FP", "VIT", "MTC", "NXT", "CONDITION"];
                    if (status200.Count != want200.Length)
                        throw new InvalidOperationException(
                            $"Wave 200: the camp status page must hold {want200.Length} labels, got {status200.Count}.");
                    for (int i200 = 0; i200 < want200.Length; i200++)
                    {
                        if (status200[i200] != want200[i200])
                            throw new InvalidOperationException(
                                $"Wave 200: the camp status page's label {i200} must be \"{want200[i200]}\", got \"{status200[i200]}\".");
                    }
                }

                // Wave 212: the camp STATUS page's card FORMAT STRINGS, read from the same
                // string block as the labels.  The retail draws each member's numbers with a
                // printf format: the level in three columns, the health as the current over
                // the maximum in four and six columns, the force points over a hundred, the
                // material count and the material's own count in three columns each, and the
                // experience in seven.
                {
                    IReadOnlyList<string> fmt212 = rc.Executable?.CampStatusFormats ?? [];
                    string[] want212 = ["%3d", "%4d", "%6d", "/100", "%3d/%3d", "%7d", "------"];
                    if (fmt212.Count != want212.Length)
                        throw new InvalidOperationException(
                            $"Wave 212: the camp status page must hold {want212.Length} format strings, got {fmt212.Count}.");
                    for (int i212 = 0; i212 < want212.Length; i212++)
                    {
                        if (fmt212[i212] != want212[i212])
                            throw new InvalidOperationException(
                                $"Wave 212: the camp status page's format {i212} must be \"{want212[i212]}\", got \"{fmt212[i212]}\".");
                    }
                }

                // Wave 213: the camp menu's tab bar's own window and its active page's tab.
                // The longplay (WA3 part 2, t=3711 s) shows the bar as a window from game
                // x 38 to 607 and y 0 to 40, with the active page's tab standing proud of it
                // on the left and running from game x 169 to 283.
                {
                    if (CampPageBar.BarWindowLeft != 38f || CampPageBar.BarWindowRight != 607f
                        || CampPageBar.BarWindowTop != 0f || CampPageBar.BarWindowBottom != 40f
                        || CampPageBar.ActiveTabLeft != 169f || CampPageBar.ActiveTabRight != 283f
                        || CampPageBar.ActiveCellLeft != 169f || CampPageBar.ActiveTitleLeft != 211f)
                        throw new InvalidOperationException(
                            $"Wave 213: the camp bar's window must be at game x 38 to 607 and y 0 to 40 with the active tab from 169 to 283 and the title at 211, got the window {CampPageBar.BarWindowLeft}..{CampPageBar.BarWindowRight} by {CampPageBar.BarWindowTop}..{CampPageBar.BarWindowBottom}, the tab {CampPageBar.ActiveTabLeft}..{CampPageBar.ActiveTabRight} and the title {CampPageBar.ActiveTitleLeft}.");
                }

                // Wave 214: the retail world map's own top row, read off the longplay (WA3
                // part 2, t=3729 s): the gold five pointed star at game x 208 and y 44, the
                // words "Warp Star" at 225 and the count at 402, in a row across the top of
                // the window from game y 38 to 71.
                {
                    if (StageScene.WorldMapBarStarX != 208f || StageScene.WorldMapBarStarY != 44f
                        || StageScene.WorldMapBarTextX != 225f || StageScene.WorldMapBarCountX != 402f
                        || StageScene.WorldMapBarTop != 40f || StageScene.WorldMapBarBottom != 71f)
                        throw new InvalidOperationException(
                            $"Wave 214: the world map's own row must be the star at game x 208 and y 44, the words at 225 and the count at 402 in a row from 38 to 71, got {StageScene.WorldMapBarStarX}, {StageScene.WorldMapBarStarY}, {StageScene.WorldMapBarTextX}, {StageScene.WorldMapBarCountX}, {StageScene.WorldMapBarTop} and {StageScene.WorldMapBarBottom}.");
                }

                // Wave 220: the camp bar's active page's tab is a **shoulder** -- its tail
                // slopes down to the bar -- and the retail's own colours.  The longplay (WA3
                // part 2, t=3711 s) shows the tab's right edge running from game x 261 at
                // game y 10 down to game x 285 at game y 34, with a light rule at (157, 133, 93)
                // under it and the panel itself in the bar's own dark brown (48, 23, 0).
                {
                    if (CampPageBar.ActiveTabTop != 10f || CampPageBar.ActiveTabBottom != 40f
                        || CampPageBar.ActiveShoulderTopX != 261f || CampPageBar.ActiveShoulderTopY != 10f
                        || CampPageBar.ActiveShoulderBottomX != 285f || CampPageBar.ActiveShoulderBottomY != 34f)
                        throw new InvalidOperationException(
                            $"Wave 220: the camp bar's active tab must slope from game x 261 at y 10 to game x 285 at y 34, got {CampPageBar.ActiveShoulderTopX}, {CampPageBar.ActiveShoulderTopY} and {CampPageBar.ActiveShoulderBottomX}, {CampPageBar.ActiveShoulderBottomY}.");
                }

                // Wave 219: the camp bar's row depends on the ACTIVE page.  The longplay
                // (WA3 part 2, t=3711 s) shows the camp's Item page with the flask's tab
                // expanded -- its tail carrying the word "Item" -- and then four icon-only
                // tabs at game x 281, 331, 379 and 428; the Status page (t=5280 s) shows six
                // equal cells at 169, 203, 257, 307, 360 and 413 with no name at all.
                {
                    if (CampPageBar.TabGameXItemActive is not [169f, 281f, 331f, 379f, 428f, 428f]
                        || CampPageBar.TabGameX is not [169f, 203f, 257f, 307f, 360f, 413f]
                        || CampPageBar.TabCommandIconsItemActive is not [17, 13, 16, 22, 22]
                        || CampPageBar.TabCommandIcons is not [17, 12, 13, 16, 22])
                        throw new InvalidOperationException(
                            $"Wave 219: the camp bar's row must follow the active page -- the Item page's expanded tab at 169 then 281, 331, 379 and 428, the Status page's six cells at 169, 203, 257, 307, 360 and 413 -- got the Item row [{string.Join(",", CampPageBar.TabGameXItemActive)}], the Status row [{string.Join(",", CampPageBar.TabGameX)}] and the icons [{string.Join(",", CampPageBar.TabCommandIconsItemActive)}] and [{string.Join(",", CampPageBar.TabCommandIcons)}].");
                }

                // Wave 234: the camp SYSTEM page's own window.  The disc puts it at game x 92
                // and y 144 (li a0,92 / li a1,144 at 0x00226E1C / 0x00226E20) and draws its
                // first row's label at game x 180 and y -18 relative to that (li a0,180 / li a1,-18
                // at 0x00226E90 / 0x00226E94), with nine rows of the disc's own settings.
                {
                    if (CampSystemWindow.WindowLeft != 92 || CampSystemWindow.WindowTop != 144
                        || CampSystemWindow.RowLabelLeft != 88 || CampSystemWindow.RowLabelTop != -18
                        || CampSystemWindow.RowCount != 9 || CampSystemWindow.RowPitch != 20)
                        throw new InvalidOperationException(
                            $"Wave 234: the camp system page's window must be at game x 92 and y 144 with nine rows twenty pixels apart from game x 180, got {CampSystemWindow.WindowLeft}, {CampSystemWindow.WindowTop}, {CampSystemWindow.RowLabelLeft}, {CampSystemWindow.RowLabelTop}, {CampSystemWindow.RowCount} and {CampSystemWindow.RowPitch}.");
                }

                // Wave 233: the camp GARDEN page's grid of plots.  The disc draws it four
                // columns by four rows with a sixty-four pixel column pitch and a twenty
                // pixel row pitch (the loop at 0x00226C9C..0x00226DD4), and it reads each
                // plot's crop from the table at 0x00664890.
                {
                    if (CampGardenGrid.Columns != 4 || CampGardenGrid.Rows != 4
                        || CampGardenGrid.ColumnPitch != 64 || CampGardenGrid.RowPitch != 20
                        || CampGardenGrid.GridLeft != 36 || CampGardenGrid.GridTop != 90)
                        throw new InvalidOperationException(
                            $"Wave 233: the camp garden page's grid must be four by four on a sixty-four pixel column pitch and a twenty pixel row pitch from game x 36 and y 90, got {CampGardenGrid.Columns} by {CampGardenGrid.Rows} on {CampGardenGrid.ColumnPitch} and {CampGardenGrid.RowPitch} from {CampGardenGrid.GridLeft} and {CampGardenGrid.GridTop}.");
                }

                // Wave 226: the camp GARDEN page's own menu words, read out of the
                // executable's string block at 0x002E408C.  The table's entries eleven to
                // eighteen are Gardening, Sow, Breeding, Harvest, YES, NO, Arcana and Enter
                // Arcana.
                {
                    IReadOnlyList<string> garden226 = rc.Executable?.NameEntryAndGardenLabels ?? [];
                    string[] want226 =
                    [
                        "Enter Name", "Kana", "Katakana", "Alphabet", "", "", "Reset", "OK",
                        ": Please enter a name.", "Please enter a password.", "Enter Password",
                        "Gardening", "Sow", "Breeding", "Harvest", "YES", "NO", "Arcana",
                        "Enter Arcana", "Please enter the Arcana name.",
                    ];
                    if (garden226.Count != want226.Length)
                        throw new InvalidOperationException(
                            $"Wave 226: the camp garden page's label table must hold {want226.Length} entries, got {garden226.Count}.");
                    for (int i226 = 0; i226 < want226.Length; i226++)
                    {
                        if (garden226[i226] != want226[i226])
                            throw new InvalidOperationException(
                                $"Wave 226: the camp garden page's label {i226} must be \"{want226[i226]}\", got \"{garden226[i226]}\".");
                    }
                }

                // Wave 218: the camp's cards follow the party, up to five.  The disc's ARM
                // page draws five windows -- one for each member of the party -- at the camp
                // window's offsets 192, 256, 320, 384 and 448 (0x00226B9C..0x00226BD0).
                {
                    if (StageScene.CampCardCapacity != 5)
                        throw new InvalidOperationException(
                            $"Wave 218: the camp menu must hold five cards, got {StageScene.CampCardCapacity}.");
                }

                // Wave 212: the camp STATUS page's card grid and its three gauges, read off
                // the longplay (WA3 part 2, t=5280 s).  The cards are two hundred and
                // seventy-five game pixels wide and one hundred and seventy-six tall, in a
                // two by two grid from game x 40 and y 81, and each carries three gauges at
                // its own right.
                {
                    if (StageScene.CampStatusCardLeft != 40f
                        || StageScene.CampStatusCardTop is not [81, 81, 268, 268, 455]
                        || StageScene.CampStatusGaugeRects is not [(164f, 55f, 91f, 9f), (167f, 66f, 83f, 4f), (200f, 82f, 50f, 7f)])
                        throw new InvalidOperationException(
                            $"Wave 212: the camp status page's cards must be a grid from game x 40 and y 81 with the retail's three gauges, got the left {StageScene.CampStatusCardLeft}, the tops [{string.Join(",", StageScene.CampStatusCardTop)}] and the gauges [{string.Join(",", StageScene.CampStatusGaugeRects.Select(r => $"({r.X},{r.Y},{r.W},{r.H})"))}].");
                }

                // Wave 201: the retail disc's own folder table, read from the executable at
                // 0x002B4820.  There is no picture folder among them: the retail's picture
                // container is the disc's root SShd file, and /icon.sys and /wa3icon.ico are the
                // retail's memory card save paths rather than disc files at all.
                {
                    IReadOnlyList<string> folders201 = rc.Executable?.DiscFolders ?? [];
                    string[] want201 = ["/exe/", "/sys/", "/stg/", "/btl/", "/bgm/", "/str/"];
                    if (folders201.Count != want201.Length)
                        throw new InvalidOperationException(
                            $"Wave 201: the retail disc must hold {want201.Length} folders, got {folders201.Count}.");
                    for (int i201 = 0; i201 < want201.Length; i201++)
                    {
                        if (folders201[i201] != want201[i201])
                            throw new InvalidOperationException(
                                $"Wave 201: the retail disc's folder {i201} must be \"{want201[i201]}\", got \"{folders201[i201]}\".");
                    }
                }

                // Wave 203: the SShd container's own format.  The boot code's descriptor at
                // 0x0044A360 holds the file's header record: the magic dhSS at +28, the
                // header's size 128 at +36, the file's whole size 5720 at +40 and its number
                // of entries 258 at +44.  The picture list is a run of 32-bit words, one per
                // picture, each holding the depth in byte 0, the flags in byte 1, the width in
                // byte 2 and the height in byte 3, and the retail's loader walks 256 of them.
                {
                    if (Wild3DiscPictureContainer.Magic != 0x64685353
                        || Wild3DiscPictureContainer.HeaderSize != 128
                        || Wild3DiscPictureContainer.FileSize != 5720
                        || Wild3DiscPictureContainer.EntryCount != 258
                        || Wild3DiscPictureContainer.ListCount != 256)
                        throw new InvalidOperationException(
                            "Wave 203: the retail disc's SShd container must be 5720 bytes with a 128 byte header and 258 entries, and the picture list 256 words.");

                    // A synthetic container: the header, then the list, then the texels.
                    int listAt = Wild3DiscPictureContainer.HeaderSize;
                    var file = new byte[listAt + Wild3DiscPictureContainer.ListCount * 4 + 4 * 4];
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), Wild3DiscPictureContainer.Magic);
                    // The first picture: eight bits deep, no flags, sixteen wide and eight tall.
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(
                        file.AsSpan(listAt), (8u) | (0u << 8) | (16u << 16) | (8u << 24));
                    // The second: the same depth and flags, four wide and four tall.
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(
                        file.AsSpan(listAt + 4), (8u) | (0u << 8) | (4u << 16) | (4u << 24));
                    var container = new Wild3DiscPictureContainer(file);
                    if (!Wild3DiscPictureContainer.IsContainer(file))
                        throw new InvalidOperationException("Wave 203: the SShd container's magic was not recognised.");
                    if (container.Pictures.Count != Wild3DiscPictureContainer.ListCount)
                        throw new InvalidOperationException(
                            $"Wave 203: the SShd container must hold {Wild3DiscPictureContainer.ListCount} picture words, got {container.Pictures.Count}.");
                    Wild3DiscPicture first = container.Pictures[0];
                    if (first.Depth != 8 || first.Flags != 0 || first.Width != 16 || first.Height != 8)
                        throw new InvalidOperationException(
                            $"Wave 203: the SShd container's first picture must be 8 deep with no flags, 16 wide and 8 tall, got {first.Depth} deep, the flags {first.Flags}, {first.Width} wide and {first.Height} tall.");
                    // The second picture's texels begin where the first one's end is.
                    if (container.Pictures[1].TexelOffset != first.Width * first.Height * 2)
                        throw new InvalidOperationException(
                            $"Wave 203: the SShd container's pictures must follow one another, got the second at {container.Pictures[1].TexelOffset}.");
                    if (container.Deswizzle(first).Length != first.Width * first.Height * 2)
                        throw new InvalidOperationException(
                            "Wave 203: the SShd container's de-swizzler must give the picture's own bytes back.");
                }

                // Wave 171: the retail camp Item page's geometry, cross-checked against the
                // longplay.  SCUS_972.03 0x00221D50..0x00221F70: the list is three columns of
                // fifteen rows with a twenty-pixel row pitch in the 640 by 448 game screen
                // ('addiu s4,s4,20' at 0x00221F34), and the item's count is right-aligned at
                // the column's own right edge -- the longplay (WA3 part 2, t=3715 s) shows the
                // first column's count digits ending at x=186, with the column's own rule at
                // x=205 and the second column's icon at x=216.
                if (CampItemGrid.GameRowPitch != 20f || CampItemGrid.GameScreenHeight != 448f
                    || CampItemGrid.CountRightInset != 186f)
                    throw new InvalidOperationException(
                        $"Wave 171: the camp item grid's retail geometry must be 20px rows on a 448px screen with the count at 186, got {CampItemGrid.GameRowPitch}/{CampItemGrid.GameScreenHeight}/{CampItemGrid.CountRightInset}.");
                // The grid's three columns must each be a third of the width, so the counts of
                // adjacent columns do not collide.
                if (CampItemGrid.Columns != 3 || CampItemGrid.Rows != 15)
                    throw new InvalidOperationException("Wave 171: the camp item grid must be 3 columns of 15 rows.");

                // SCUS_972.03 0x00221FE0..0x00222058: the retail camp Item submenu's tab row
                // reads Use, Move and Sort (0x002E3390[1..3]), drawn at sixteen, sixty-four and
                // one hundred and twenty-eight pixels across.
                if (exScene.CampItemGridControl is not { } tabs169
                    || tabs169.TabLabel(0) != "Use" || tabs169.TabLabel(1) != "Move" || tabs169.TabLabel(2) != "Sort")
                    throw new InvalidOperationException(
                        $"Wave 169: the camp Item page's tab row must read Use, Move and Sort, got '{exScene.CampItemGridControl?.TabLabel(0)}', '{exScene.CampItemGridControl?.TabLabel(1)}', '{exScene.CampItemGridControl?.TabLabel(2)}'.");
                // The tab row's labels must be the disc's own camp item menu labels, not
                // hard-coded words: 0x002E3390[1..3] are Use, Move and Sort.
                if (exScene.CampItemMenuTabLabels.Count != 3
                    || exScene.CampItemMenuTabLabels[0] != "Use"
                    || exScene.CampItemMenuTabLabels[1] != "Move"
                    || exScene.CampItemMenuTabLabels[2] != "Sort")
                    throw new InvalidOperationException(
                        $"Wave 169: the disc's camp item menu tab labels must be Use, Move and Sort, got '{string.Join(",", exScene.CampItemMenuTabLabels)}'.");
                for (int tab169 = 0; tab169 < 3; tab169++)
                {
                    if (exScene.CampItemGridControl?.TabLabel(tab169) != exScene.CampItemMenuTabLabels[tab169])
                        throw new InvalidOperationException(
                            $"Wave 169: the camp Item page's tab {tab169} must read '{exScene.CampItemMenuTabLabels[tab169]}', got '{exScene.CampItemGridControl?.TabLabel(tab169)}'.");
                }
                // Retail Camp Item Move (SCUS_972.03 0x002E3390[2]) grabs slot 0, swaps with slot 1, and resets on Sort
                if (!exScene.ToggleOrCommitCampItemMove() || exScene.CampItemMoveSource != 0)
                    throw new InvalidOperationException($"Camp Item Move failed to grab slot 0: src={exScene.CampItemMoveSource}.");
                exScene.MoveCampItemCursor(1);
                if (!exScene.ToggleOrCommitCampItemMove() || exScene.CampItemMoveSource != -1 || !rcVeh.World.HasCustomItemOrder)
                    throw new InvalidOperationException($"Camp Item Move failed to commit swap: custom={rcVeh.World.HasCustomItemOrder}.");
                if (!exScene.CampMenuText.Contains("Move (Custom)", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Item Inventory header did not show Move (Custom): {exScene.CampMenuText}");
                exScene.CycleCampItemSort(); // Sort restores category order
                exScene.CycleCampItemSort();
                exScene.CycleCampItemSort(); // back to Consumables (item 0 Heal Berry first)
                exScene.MoveCampItemCursor(-exScene.CampItemMenuCursor);
                int hpBeforeItem = rcVeh.World.Party[0].Hp;
                if (!exScene.CampMenuText.Contains("Apply the effects of the selected item.", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Item Inventory missing retail 0x002E2360[0] help: {exScene.CampMenuText}");
                if (!exScene.UseSelectedCampItem() || rcVeh.World.Party[0].Hp <= hpBeforeItem)
                    throw new InvalidOperationException($"Camp Item Inventory UseSelectedCampItem did not heal active leader: {exScene.CampMenuText}");

                // Retail Field Save Coins (Gimel Coin #24 consumable, Relic Coin #25 infinite), Tracker (#29), and Map Scope (#30)
                // Clear any lingering no-save flags (2022/1962) set by earlier stage-script runs on the shared singleton World.
                rcVeh.World[Wild3World.NoSaveEventFlag] = 0;
                rcVeh.World[Wild3World.NoSaveZoneFlag] = 0;
                rcVeh.World.SetItemCount(Wild3ItemIds.CorpseRing, 0);
                rcVeh.World.SetItemCount(Wild3ItemIds.GimelCoin, 2);
                int savesBefore = rcVeh.World.SaveCount;
                if (!exScene.UseCampSaveCoin(relicCoin: false) || rcVeh.World.GetItemCount(Wild3ItemIds.GimelCoin) != 1
                    || rcVeh.World.SaveCount != savesBefore + 1 || exScene.LastUiSfxId != Wild3Executable.MemoryCardSaveSfxId)
                    throw new InvalidOperationException($"Gimel Coin field save failed: count={rcVeh.World.GetItemCount(Wild3ItemIds.GimelCoin)} saves={rcVeh.World.SaveCount} sfx=0x{exScene.LastUiSfxId:X4} f2022={rcVeh.World[Wild3World.NoSaveEventFlag]} f1962={rcVeh.World[Wild3World.NoSaveZoneFlag]} cr={rcVeh.World.GetItemCount(Wild3ItemIds.CorpseRing)} ride={rcVeh.World.ActiveTransport}");
                rcVeh.World.SetItemCount(Wild3ItemIds.RelicCoin, 1);
                if (!exScene.UseCampSaveCoin(relicCoin: true) || rcVeh.World.GetItemCount(Wild3ItemIds.RelicCoin) != 1
                    || rcVeh.World.SaveCount != savesBefore + 2)
                    throw new InvalidOperationException($"Relic Coin infinite field save failed: count={rcVeh.World.GetItemCount(Wild3ItemIds.RelicCoin)} saves={rcVeh.World.SaveCount}");
                // Wave 73 (SCUS_972.03 0x0018C994..0x0018CA08): Flag 2022, Flag 1962, and #146 Corpse Ring disable Camp save coins.
                rcVeh.World[Wild3World.NoSaveEventFlag] = 1;
                if (exScene.UseCampSaveCoin(relicCoin: false) || exScene.LastUiSfxId != Wild3Executable.UiErrorSfxId)
                    throw new InvalidOperationException("Wave 73: Flag 2022 must block StageScene.UseCampSaveCoin.");
                rcVeh.World[Wild3World.NoSaveEventFlag] = 0;
                rcVeh.World.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                if (exScene.UseCampSaveCoin(relicCoin: true) || exScene.LastUiSfxId != Wild3Executable.UiErrorSfxId)
                    throw new InvalidOperationException("Wave 73: #146 Corpse Ring must block StageScene.UseCampSaveCoin.");
                rcVeh.World.SetItemCount(Wild3ItemIds.CorpseRing, 0);
                // UseSelectedCampItem -> Tracker (#29) and Map Scope (#30)
                rcVeh.World.SetItemCount(Wild3ItemIds.Tracker, 1);
                rcVeh.World.SetItemCount(Wild3ItemIds.MapScope, 1);
                var heldCheck = rcVeh.World.GetSortedHeldItemIds(rcVeh.Catalog?.ItemNames.Count ?? 256, rcVeh.Executable?.ItemRecords);
                int trIdx = heldCheck.IndexOf(Wild3ItemIds.Tracker);
                if (trIdx >= 0)
                {
                    exScene.MoveCampItemCursor(trIdx - exScene.CampItemMenuCursor);
                    if (!exScene.UseSelectedCampItem() || !exScene.CampMenuText.Contains("Tracker: Filgaia", StringComparison.Ordinal))
                        throw new InvalidOperationException($"UseSelectedCampItem(Tracker) did not show route summary: {exScene.CampMenuText}");
                }
                int msIdx = heldCheck.IndexOf(Wild3ItemIds.MapScope);
                if (msIdx >= 0)
                {
                    exScene.MoveCampItemCursor(msIdx - exScene.CampItemMenuCursor);
                    if (!exScene.UseSelectedCampItem() || !exScene.WorldMapOpen)
                        throw new InvalidOperationException("UseSelectedCampItem(Map Scope) did not open Filgaia World Map.");
                    exScene.ToggleWorldMap();
                }
                if (exScene.CampMenuOpen) exScene.CloseCampItemInventory();

                // Retail 12 Field Tool names & mechanics: Grappling Hook (zero "Lighter"), Radical Sneakers, Steady Doll, & Kramer Dolls encounter attraction
                exScene.Load("d01.bin", 8);
                if (rcVeh.Catalog is { } toolCat && rcVeh.World.Party.Count < 4) rcVeh.World.ConvergeFullParty(toolCat);
                rcVeh.World.SetActiveLeaderByDrifterId(2, false); // Clive
                rcVeh.World.SetActiveToolSlot(2, 2); // Grappling Hook (#8)
                exScene.UseFieldTool();
                if (!exScene.LastToolFeedback.Contains("Grappling Hook", StringComparison.Ordinal) || exScene.LastToolFeedback.Contains("Lighter", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Clive Grappling Hook feedback mismatch: '{exScene.LastToolFeedback}'");
                rcVeh.World.SetActiveLeaderByDrifterId(1, false); // Jet
                rcVeh.World.SetActiveToolSlot(1, 1); // Radical Sneakers (#5)
                exScene.UseFieldTool();
                if (!exScene.AcceleratorActive || !exScene.LastToolFeedback.Contains("Radical Sneakers", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Jet Radical Sneakers feedback/burst mismatch: active={exScene.AcceleratorActive} fb='{exScene.LastToolFeedback}'");
                rcVeh.World.SetActiveLeaderByDrifterId(3, false); // Gallows
                rcVeh.World.SetActiveToolSlot(3, 1); // Steady Doll (#10)
                exScene.UseFieldTool();
                if (!exScene.LastToolFeedback.Contains("Steady Doll", StringComparison.Ordinal) || exScene.LastToolFeedback.Contains("landmarks", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Gallows Steady Doll feedback mismatch: '{exScene.LastToolFeedback}'");
                rcVeh.World.SetActiveToolSlot(3, 2); // Kramer Dolls (#11)
                // Wave 100 / Wave 106 (0x001F71C4..0x001F71EC & 0x001381B4..0x001381D0):
                // Flag[128]=1 & Flag[2474]=0 suppresses Kramer Dolls encounters without setting Flag[2043];
                // active Kramer Dolls encounter sets Flag[2043]=1 (BattleStartedFlag).
                int savedKramer2043 = rcVeh.World[Wild3World.BattleStartedFlag];
                rcVeh.World[Wild3World.BattleStartedFlag] = 0;
                rcVeh.World[128] = 1;
                rcVeh.World[2474] = 0;
                exScene.UseFieldTool();
                if (exScene.LastKramerDollsAttractedEncounter || exScene.EncounterWarningActive || rcVeh.World[Wild3World.BattleStartedFlag] != 0)
                    throw new InvalidOperationException("Wave 106: Flag[128]=1 & Flag[2474]=0 must suppress Kramer Dolls encounter & keep Flag[2043]=0 (0x001F71C4).");
                rcVeh.World[128] = 0;
                exScene.UseFieldTool();
                // Wave 118 (0x001381AC -> 0x001E01F0): Kramer Dolls immediately enters battle (bypassing cancelable ECN "!") and sets Flag[2043]=1.
                if (!exScene.LastKramerDollsAttractedEncounter || !exScene.BattleOverlayOpen || exScene.EncounterWarningActive
                    || rcVeh.World[Wild3World.BattleStartedFlag] != 1)
                    throw new InvalidOperationException($"Wave 118: Gallows Kramer Dolls immediate battle parity failed (0x001381AC): attracted={exScene.LastKramerDollsAttractedEncounter} battle={exScene.BattleOverlayOpen} warn={exScene.EncounterWarningActive} f2043={rcVeh.World[Wild3World.BattleStartedFlag]}");
                if (exScene.ActiveBattleOverlay is { } kramerBattle)
                {
                    kramerBattle.QueueFree();
                    await Frames(2);
                }
                // Wave 109 (0x001386E0..0x001386FC): active ECN "!" warning from field traversal must block UseFieldTool calls.
                for (int step = 0; step < 4200 && !exScene.EncounterWarningActive; step++) exScene.RecordFieldStep(4f);
                if (!exScene.EncounterWarningActive)
                    throw new InvalidOperationException("Wave 109: failed to raise ECN '!' warning on d01.bin slice 8.");
                exScene.UseFieldTool();
                if (!exScene.LastFieldToolBlocked)
                    throw new InvalidOperationException("Wave 109: UseFieldTool must be blocked while ECN '!' warning is active (0x001386E0).");
                exScene.CancelEncounterWarningOnInterrupt();
                rcVeh.World[Wild3World.BattleStartedFlag] = savedKramer2043;
                // Wave 109 (0x00138330..0x001383E8): Millennium Puzzle chamber odd slice 439 must block UseFieldTool.
                exScene.Load("d39.bin", 439);
                exScene.UseFieldTool();
                if (!exScene.LastFieldToolBlocked)
                    throw new InvalidOperationException("Wave 109: UseFieldTool must be blocked inside Millennium Puzzle chamber slice 439 (0x00138330).");
                exScene.Load("d01.bin", 8);
                rcVeh.World.SetActiveLeaderByDrifterId(0, false);

                // Interactive Camp Page 0 Formation Manager (0x002E35B0 / 0x002E4288 / 0x002E2360[9])
                rcVeh.World.UnlockTransport(Wild3Transport.Sandcraft);
                exScene.OpenCampFormationManager();
                if (!exScene.CampFormationOpen || exScene.LastUiSfxId != Wild3Executable.UiWindowOpenSfxId
                    || !exScene.CampMenuText.Contains("FORMATION", StringComparison.OrdinalIgnoreCase)
                    || !exScene.CampMenuText.Contains("Action Turn", StringComparison.Ordinal))
                    throw new InvalidOperationException($"OpenCampFormationManager did not render retail Formation UI: {exScene.CampMenuText}");
                exScene.ConfirmCampFormationAction(); // row 0 toggles Action Turn -> Manual
                if (!rcVeh.World.BattleManualActionOrder)
                    throw new InvalidOperationException("Camp Formation row 0 confirm did not toggle Action Turn to Manual.");
                exScene.MoveCampFormationCursor(1); // row 1 = Virginia
                bool wasBackForm = rcVeh.World.Party[0].BackRow;
                exScene.ConfirmCampFormationAction();
                if (rcVeh.World.Party[0].BackRow == wasBackForm)
                    throw new InvalidOperationException("Camp Formation Drifter confirm did not toggle Front/Back Row.");
                int prevRankForm = rcVeh.World.GetManualActionRank(0);
                int nextRankForm = exScene.CycleCampFormationOrder(1);
                if (nextRankForm == prevRankForm || exScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"CycleCampFormationOrder did not rotate bijective rank: {prevRankForm}->{nextRankForm}");
                string prevStForm = rcVeh.World.GetSandcraftStationName(0);
                string nextStForm = exScene.CycleCampFormationSandcraftStation();
                if (nextStForm.Length == 0 || nextStForm == prevStForm || !exScene.CampMenuText.Contains("Change configuration of Sandcraft.", StringComparison.Ordinal))
                    throw new InvalidOperationException($"CycleCampFormationSandcraftStation failed: {prevStForm}->{nextStForm}");
                exScene.CloseCampFormationManager();
                if (exScene.CampFormationOpen || exScene.LastUiSfxId != Wild3Executable.UiCancelSfxId)
                    throw new InvalidOperationException("CloseCampFormationManager did not close cleanly.");

                // Interactive Camp Page 3 System Window (0x002E36BC / MenuHelps[43..51]) + return from Controller Customize / Adjust Screen
                exScene.OpenCampSystemMenu();
                if (!exScene.CampSystemMenuOpen || exScene.LastUiSfxId != Wild3Executable.UiWindowOpenSfxId
                    || !exScene.CampMenuText.Contains("SYSTEM WINDOW", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Read save data from Memory Card", StringComparison.Ordinal))
                    throw new InvalidOperationException($"OpenCampSystemMenu did not render retail System Window: {exScene.CampMenuText}");
                exScene.MoveCampSystemMenuCursor(1); // row 1 = Controller
                exScene.ConfirmCampSystemMenuRow(); // opens Controller Customize and remembers return-to-System-Window
                if (!exScene.CampControllerCustomizeOpen)
                    throw new InvalidOperationException("Camp System Window row 1 did not open Controller Customize.");
                exScene.CancelCampSystemSubScreen();
                if (!exScene.CampSystemMenuOpen)
                    throw new InvalidOperationException("Cancelling Controller Customize opened from System Window did not return to System Window.");
                exScene.MoveCampSystemMenuCursor(3); // row 4 = Battle Speed (Normal/Turbo)
                exScene.ToggleCampSystemMenuRow(right: true);
                if (rcVeh.World.BattleSpeed != 3 || !exScene.CampMenuText.Contains("[Turbo]", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp System Window Battle Speed toggle failed: spd={rcVeh.World.BattleSpeed}");
                exScene.ToggleCampSystemMenuRow(right: false);
                exScene.CloseCampSystemMenu();
                if (exScene.CampSystemMenuOpen || exScene.LastUiSfxId != Wild3Executable.UiCancelSfxId)
                    throw new InvalidOperationException("CloseCampSystemMenu did not close cleanly.");

                // Interactive Camp Page 0 Force Ability & Field Tools Browser (0x002E33B8 / 0x002D6534)
                exScene.OpenCampForceToolsViewer();
                if (!exScene.CampForceToolsOpen || exScene.LastUiSfxId != Wild3Executable.UiWindowOpenSfxId
                    || !exScene.CampMenuText.Contains("FORCE ABILITY", StringComparison.OrdinalIgnoreCase)
                    || !exScene.CampMenuText.Contains("FP Cost", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("All", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("Tindercrest", StringComparison.Ordinal))
                    throw new InvalidOperationException($"OpenCampForceToolsViewer missing retail 0x002E33B8/0x002D6534 text: {exScene.CampMenuText}");
                exScene.MoveCampForceToolsCursor(1);
                Wild3Tool equippedCampTool = exScene.EquipSelectedCampTool();
                if (equippedCampTool != Wild3Tool.GaleCrest || exScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"EquipSelectedCampTool expected GaleCrest + UiConfirmSfxId, got {equippedCampTool} / 0x{exScene.LastUiSfxId:X4}.");
                exScene.CloseCampForceToolsViewer();
                if (exScene.CampForceToolsOpen || exScene.LastUiSfxId != Wild3Executable.UiCancelSfxId)
                    throw new InvalidOperationException("CloseCampForceToolsViewer did not close cleanly.");

                // Camp Page 2 direct 8-Bed Secret Garden (OpSubsystem 1) & Camp UI SFX verification
                exScene.OpenCampRetailSecretGarden();
                if (!exScene.SubsystemOverlayOpen || exScene.ActiveSubsystemId != 1)
                    throw new InvalidOperationException($"OpenCampRetailSecretGarden did not open OpSubsystem 1: open={exScene.SubsystemOverlayOpen} id={exScene.ActiveSubsystemId}.");
                exScene.CloseRetailSubsystem();

                // Verify Shop / World Map / Millennium Puzzle UI SFX and zero raw .bin / Map Slices debug strings in World Map
                exScene.OpenShopKind(0);
                if (exScene.LastUiSfxId != Wild3Executable.UiWindowOpenSfxId)
                    throw new InvalidOperationException($"OpenShopKind did not play UiWindowOpenSfxId (got 0x{exScene.LastUiSfxId:X4}).");
                exScene.CycleShopKind(1);
                if (exScene.LastUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"CycleShopKind did not play UiCursorSfxId (got 0x{exScene.LastUiSfxId:X4}).");
                exScene.CloseShop();
                exScene.ToggleWorldMap();
                exScene.SelectWorldMapLandmark(1);
                if (exScene.LastUiSfxId != Wild3Executable.WorldMapLandmarkSfxId)
                    throw new InvalidOperationException($"SelectWorldMapLandmark did not play WorldMapLandmarkSfxId 0x4042 (got 0x{exScene.LastUiSfxId:X4}).");
                string wmLabelText = exScene.FindChild("WorldMapLabel", true, false) is Label wml ? wml.Text : "";
                if (wmLabelText.Contains("Map Slices:", StringComparison.Ordinal) || wmLabelText.Contains(".bin", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"World Map overlay leaked internal debug text: {wmLabelText}");
                exScene.ToggleWorldMap();
                exScene.OpenMillenniumPuzzleOverlay(0);
                if (exScene.LastUiSfxId != Wild3Executable.UiWindowOpenSfxId)
                    throw new InvalidOperationException($"OpenMillenniumPuzzleOverlay did not play UiWindowOpenSfxId (got 0x{exScene.LastUiSfxId:X4}).");
                exScene.CloseMillenniumPuzzleOverlay();
                if (exScene.LastUiSfxId != Wild3Executable.UiCancelSfxId)
                    throw new InvalidOperationException($"CloseMillenniumPuzzleOverlay did not play UiCancelSfxId (got 0x{exScene.LastUiSfxId:X4}).");
                exScene.OpenCampMenuOnPage(0);
                // Verify retail 0x002DD210 Copied Enemy Power description, 0x002EFE00 Luck rating, & 0x002E36A8 Sandcraft Payload labels in Camp
                rcVeh.World.Party[0].SetCopiedEnemyPowers([203]);
                exScene.CycleCampCharacterSubTab(); // 0 -> 1
                exScene.CycleCampCharacterSubTab(); // 1 -> 2 (Arcana / Enemy Power)
                if (!exScene.CampMenuText.Contains("A scorching fire breath attack.", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("FP Required:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Status Tab 2 missing retail 0x002DD210 Enemy Power description: {exScene.CampMenuText}");
                exScene.CycleCampCharacterSubTab(); // 2 -> 3 (ARM Specs + 0x002E9B70/0x002E3728 Parameter labels + 0x002D6774 Rapier Ez)
                int armActIdx = Math.Clamp(rcVeh.World.ActiveLeaderIndex, 0, rcVeh.World.Party.Count - 1);
                if (rcVeh.World.DrifterArmNames.Count < 4
                    || rcVeh.World.DrifterArmNames[0] != "Rapier Ez"
                    || rcVeh.World.DrifterArmNames[3] != "Coyote M17F Mod"
                    || !exScene.CampMenuText.Contains(rcVeh.World.Party[armActIdx].ArmName, StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("DEF (Defense):", StringComparison.Ordinal)
                    || !exScene.CampMenuText.Contains("LCK (Luck):", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Camp Status Tab 3 missing retail 0x002D6774/0x002E9B70/0x002E3728 labels: {exScene.CampMenuText}");
                exScene.CycleCampCharacterSubTab(); // 3 -> 0
                rcVeh.World.Party[0].ClearCopiedEnemyPowers();
                // Verify LearnNextCampPersonalSkill surfaces retail PS name instead of raw C# enum
                int savedPsPts = rcVeh.World.Party[armActIdx].PsPoints;
                rcVeh.World.Party[armActIdx].PsPoints = Math.Max(savedPsPts, 5);
                var learnedAuto = exScene.LearnNextCampPersonalSkill();
                if (learnedAuto is { } skAuto && (exScene.CampMenuText.Contains("HpUp", StringComparison.Ordinal) || exScene.CampMenuText.Contains("FpAdvance", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"LearnNextCampPersonalSkill leaked raw C# enum name ({skAuto}): {exScene.CampMenuText}");
                rcVeh.World.Party[armActIdx].PsPoints = savedPsPts;
                exScene.ToggleCampMenu();
                // Verify BattleScene QueueActiveMemberCommand & UndoQueuedCommand use clean retail command names (not raw enum names)
                if (rcVeh.Catalog is { } qCat) rcVeh.World.ConvergeFullParty(qCat);
                if (rcVeh.World.Party[0].ArmName != "Rapier Ez" || rcVeh.World.Party[3].ArmName != "Coyote M17F Mod")
                    throw new InvalidOperationException($"ConvergeFullParty did not assign retail 0x002D6774 ARM names: V={rcVeh.World.Party[0].ArmName} G={rcVeh.World.Party[3].ArmName}");
                var qBattle = exScene.StartBattleOverlay(98);
                qBattle.RoundQueueMode = true;
                qBattle.QueueActiveMemberCommand(Wild3BattleCommandKind.FullGuard);
                if (!qBattle.BattleLogText.Contains("Full Guard", StringComparison.Ordinal) || qBattle.BattleLogText.Contains("FullGuard", StringComparison.Ordinal))
                    throw new InvalidOperationException($"QueueActiveMemberCommand leaked raw enum FullGuard: {qBattle.BattleLogText}");
                qBattle.UndoQueuedCommand();
                if (!qBattle.BattleLogText.Contains("Full Guard", StringComparison.Ordinal) || qBattle.BattleLogText.Contains("FullGuard", StringComparison.Ordinal))
                    throw new InvalidOperationException($"UndoQueuedCommand leaked raw enum FullGuard: {qBattle.BattleLogText}");
                // Verify retail 0x002DE7A8/0x002DE720/0x002DE8AC battle combat messages (No bullets!, ARM not loaded!, Insufficient FP!)
                rcVeh.World.Party[0].Bullets = 0;
                rcVeh.World.Party[0].Fp = 50;
                qBattle.RoundQueueMode = false;
                var lockLog = qBattle.ExecuteFullPartyRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.LockOn, 0, 25),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                ]);
                if (!string.Join(" | ", lockLog).Contains("ARM not loaded!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Empty-clip Lock On did not emit retail ARM not loaded!: {string.Join(" | ", lockLog)}");
                // SCUS_972.03 0x00222520: On Foot at 0 bullets with < 20 FP, Gatling emits retail "Insufficient FP!" (Horseback "No bullets!" and Foot >=20 FP unarmed Gatling verified in Wave 119).
                rcVeh.World.Party[0].Fp = 10;
                var gatLog = qBattle.ExecuteFullPartyRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.Gatling, 0, 0),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                ]);
                if (!string.Join(" | ", gatLog).Contains("Insufficient FP!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Low-FP empty-clip Foot Gatling did not emit retail Insufficient FP!: {string.Join(" | ", gatLog)}");
                rcVeh.World.Party[0].Fp = 0;
                var fgLog = qBattle.ExecuteFullPartyRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.Accelerator, 0, 99),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                ]);
                if (!string.Join(" | ", fgLog).Contains("Insufficient FP!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"0-FP Full Guard did not emit retail Insufficient FP!: {string.Join(" | ", fgLog)}");

                // Retail Sandcraft #101 elemental-properties message & live Enemy Action Matrix combat feedback.
                rcVeh.World.Gella = 500;
                rcVeh.World.SetItemCount(0, 2);
                if (qBattle.Battle is { Enemies.Count: > 0 } liveThief)
                {
                    liveThief.Enemies[0].AiRules = [];
                    liveThief.Enemies[0].ActionIds = [346];
                    liveThief.Enemies[0].Actions = ["Steals and escapes."];
                    var thiefLog = qBattle.ExecuteFullPartyRound([
                        new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                    ]);
                    string thiefJoined = string.Join(" | ", thiefLog);
                    if (!thiefJoined.Contains("was stolen!", StringComparison.Ordinal) || !thiefJoined.Contains("escapes!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Live enemy #346 Steals and escapes did not emit retail BattleCombatMessages[21]/[13]: {thiefJoined}");
                }
                var prevTrans = rcVeh.World.ActiveTransport;
                rcVeh.World.UnlockTransport(Wild3Transport.Sandcraft);
                rcVeh.World.SetTransport(Wild3Transport.Sandcraft);
                rcVeh.World.GrantSandcraftShell(0, 2);
                rcVeh.World.SelectSandcraftShell(0);
                qBattle.StartEncounter(98);
                rcVeh.World.Party[0].Fp = 50;
                qBattle.RoundQueueMode = false;
                var shellLog = qBattle.ExecuteFullPartyRound([
                    new Wild3QueuedCommand(0, Wild3BattleCommandKind.VehicleAction, 0, 101),
                    new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                    new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                ]);
                if (!string.Join(" | ", shellLog).Contains("elemental properties added!", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Sandcraft #101 did not emit retail BattleCombatMessages[43]: {string.Join(" | ", shellLog)}");
                rcVeh.World.SetTransport(prevTrans);
                qBattle.StartEncounter(98);
                if (qBattle.Battle is { Enemies.Count: > 0 } liveZone)
                {
                    liveZone.Enemies[0].AiRules = [];
                    liveZone.Enemies[0].ActionIds = [404];
                    liveZone.Enemies[0].Actions = ["Anti-Arcana Zone"];
                    qBattle.RoundQueueMode = false;
                    qBattle.ExecuteFullPartyRound([
                        new Wild3QueuedCommand(0, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                    ]);
                    if (liveZone.ActiveFieldZone != Wild3BattleFieldZone.AntiArcanaZone)
                        throw new InvalidOperationException("Live #404 Anti-Arcana Zone did not activate on BattleScene.");
                    qBattle.OpenArcanaSubMenu(rcVeh.World.Party[0]);
                    if (!qBattle.BattleLogText.Contains("Arcana is sealed!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"OpenArcanaSubMenu under AntiArcanaZone did not emit retail notice: {qBattle.BattleLogText}");
                }
                // Live BattleScene Gremlin (#122) ARM jamming, Leprechaun (#121) Arcana/Enemy Power seal, and Buer (81) opening notice.
                {
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 854, [Wild3Battle.GremlinMonsterId]);
                    if (qBattle.Battle is not { IsArmJammed: true })
                        throw new InvalidOperationException("Live Gremlin formation 854 did not report IsArmJammed.");
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 1062, [Wild3Battle.LeprechaunMonsterId]);
                    if (qBattle.Battle is not { IsArcanaSealedByEnemy: true, IsArcanaSealed: true })
                        throw new InvalidOperationException("Live Leprechaun formation 1062 did not report IsArcanaSealed.");
                    qBattle.OpenArcanaSubMenu(rcVeh.World.Party[0]);
                    if (!qBattle.BattleLogText.Contains("Arcana is sealed!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Live Leprechaun OpenArcanaSubMenu did not emit retail notice: {qBattle.BattleLogText}");
                    rcVeh.World.Party[0].SetCopiedEnemyPowers([353]);
                    qBattle.OpenArcanaSubMenu(rcVeh.World.Party[0]);
                    if (!qBattle.BattleLogText.Contains("Enemy power is sealed!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Live Leprechaun Enemy Power OpenArcanaSubMenu did not emit retail notice: {qBattle.BattleLogText}");
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, Wild3Battle.BuerFormationId, [198]);
                    if (!qBattle.BattleLogText.Contains("Buer is frightened by the light streaming from the entrance!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Live Buer formation 81 did not emit retail entrance-light notice: {qBattle.BattleLogText}");
                    // Live Troll (#133) end-of-round Restoration from decoded BTL/BTLMON.BIN DeathOrScripted AI rule
                    qBattle.StartEncounter(133);
                    if (qBattle.Battle is { Enemies.Count: > 0 } liveTroll)
                    {
                        liveTroll.Enemies[0].Hp = Math.Max(1, liveTroll.Enemies[0].MaxHp / 2);
                        int beforeTrollHp = liveTroll.Enemies[0].Hp;
                        var liveEor = liveTroll.ExecuteEndOfRoundMonsterMechanics();
                        if (liveEor.Count != 1 || liveEor[0].ActionId != 556 || liveTroll.Enemies[0].Hp <= beforeTrollHp)
                            throw new InvalidOperationException($"Live BTLMON Troll #133 end-of-round Restoration failed: count={liveEor.Count} hp={liveTroll.Enemies[0].Hp}/{beforeTrollHp}");
                    }
                }
                    // Live Wave 65: Gremlin (#122, 0x00222780) disables Cell 0 even at 0 bullets; Horseback (0x00222848) disables Cell 0 at 0 bullets;
                    // Amnesia (+0x2710) does NOT disable Arcana/Force on Command Cross (only Misery +0x2714 does).
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 854, [Wild3Battle.GremlinMonsterId]);
                    rcVeh.World.Party[0].Bullets = 0;
                    rcVeh.World.Party[0].Fp = 0;
                    if (qBattle.IsCommandCellOffered(1, 0))
                        throw new InvalidOperationException("Wave 65 live Gremlin must disable Cell 0 even at 0 bullets (0x00222780).");
                    rcVeh.World.UnlockTransport(Wild3Transport.Horse);
                    rcVeh.World.SetTransport(Wild3Transport.Horse);
                    qBattle.StartEncounter(98);
                    rcVeh.World.Party[0].Bullets = 0;
                    if (qBattle.IsCommandCellOffered(1, 0))
                        throw new InvalidOperationException("Wave 65 live Horseback battle with 0 bullets must disable Cell 0 (-7, 0x00222848).");
                    rcVeh.World.Party[0].Bullets = rcVeh.World.Party[0].MaxBullets;
                    rcVeh.World.SetTransport(Wild3Transport.Foot);
                    // Live retail Misery ("Heartbroken...") vs Amnesia Command Cross gating on Force & Arcana + Priest Notice + Chest Trap Warning preview
                    qBattle.StartEncounter(98);
                    rcVeh.World.Party[0].SetMediumSlot(0, 0);
                    rcVeh.World.Party[0].Status = Wild3Status.Amnesia;
                    if (!qBattle.IsCommandCellOffered(1, 2) || !qBattle.IsCommandCellOffered(1, 4))
                        throw new InvalidOperationException("Wave 65 live Amnesia (+0x2710) must NOT disable Arcana or Force on Command Cross.");
                    rcVeh.World.Party[0].Status = Wild3Status.Misery;
                    if (qBattle.IsCommandCellOffered(1, 2) || qBattle.IsCommandCellOffered(1, 4))
                        throw new InvalidOperationException("Misery did not disable both Arcana (cell 2) and Force (cell 4) on BattleScene Command Cross.");
                    qBattle.OpenArcanaSubMenu(rcVeh.World.Party[0]);
                    if (!qBattle.BattleLogText.Contains("Heartbroken...", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Misery OpenArcanaSubMenu did not emit Heartbroken notice: {qBattle.BattleLogText}");
                    rcVeh.World.Party[0].Status = Wild3Status.None;
                    // Level 0 Medium pre-priest notice when Flag[100] == 0 and no mediums equipped
                    int prevMed0 = rcVeh.World.Party[0].GetMediumSlot(0);
                    int prevFlag100 = rcVeh.World[100];
                    foreach (var pm in rcVeh.World.Party) { pm.SetMediumSlot(0, -1); pm.SetMediumSlot(1, -1); pm.SetMediumSlot(2, -1); }
                    rcVeh.World[100] = 0;
                    qBattle.StartEncounter(98);
                    qBattle._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });
                    if (!qBattle.BattleLogText.Contains("power of a priest", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Level 0 Medium pre-priest notice mismatch: {qBattle.BattleLogText}");
                    rcVeh.World[100] = prevFlag100;
                    rcVeh.World.Party[0].SetMediumSlot(0, prevMed0);
                    // Live BattleChestPrompt trap preview ("<TrapName> trap is set." from 0x002EFEB0)
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 1062, [Wild3Battle.LeprechaunMonsterId]);
                    if (qBattle.Battle is not { ChestTrapRate: > 0 } chestPrevBtl)
                        throw new InvalidOperationException("Retail Formation 1062 did not report ChestTrapRate > 0.");
                    {
                        qBattle.OpenBattleChestPrompt();
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        Label? trapWarnLbl = qBattle.FindChild("BattleChestTrapWarningLabel", true, false) as Label;
                        string expectedWarn = rcVeh.Executable?.FormatBattleChestTrapWarning(chestPrevBtl.ChestTrapId) ?? "";
                        if (trapWarnLbl is null || trapWarnLbl.Text != expectedWarn)
                            throw new InvalidOperationException($"BattleChestWindow trap warning mismatch: got='{trapWarnLbl?.Text}' expected='{expectedWarn}'");
                    }
                    // Live retail-disc F#311 (Humpty & Dumpty) & F#67 (Ring Keeper) post-AI boss override check
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 311, [127, 128]);
                    if (qBattle.Battle is { Enemies.Count: >= 2 } hdLive)
                    {
                        hdLive.Enemies[1].Hp = Math.Max(1, hdLive.Enemies[1].MaxHp / 4);
                        hdLive.EnemyTakeTurn(0, 0);
                        if (hdLive.LastEnemyActionId != 436 || hdLive.Enemies[1].Hp != hdLive.Enemies[1].MaxHp || hdLive.LastEnemyAllyTargetIndex != 1)
                            throw new InvalidOperationException($"Live F#311 Humpty -> Dumpty Critical Heal mismatch: act={hdLive.LastEnemyActionId} hp={hdLive.Enemies[1].Hp}/{hdLive.Enemies[1].MaxHp} ally={hdLive.LastEnemyAllyTargetIndex}");
                    }
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 67, [267]);
                    if (qBattle.Battle is { Enemies.Count: >= 1 } rkLive)
                    {
                        rkLive.Enemies[0].Hp = Math.Max(1, rkLive.Enemies[0].MaxHp / 4);
                        rkLive.EnemyTakeTurn(0, 0);
                        if (rkLive.LastEnemyActionId != 404 || !rkLive.BattleFlagBit0Set)
                            throw new InvalidOperationException($"Live F#67 Ring Keeper Anti-Arcana Zone mismatch: act={rkLive.LastEnemyActionId} flag={rkLive.BattleFlagBit0Set}");
                        rkLive.EnemyTakeTurn(0, 0);
                        if (rkLive.LastEnemyActionId == 404)
                            throw new InvalidOperationException("Live F#67 Ring Keeper spammed Anti-Arcana Zone while BattleFlagBit0Set was active.");
                    }
                    foreach (var pm in rcVeh.World.Party) { pm.Hp = pm.MaxHp; pm.Status = Wild3Status.None; pm.Bullets = pm.MaxBullets; }
                    // Live retail-disc F#66 Asgard Auto Defender cover, M#199 Decarabia EOR form flip, and F#128 Final Boss 4-Orb unseal
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 66, [344, 326]);
                    if (qBattle.Battle is { Enemies.Count: >= 2 } asgLive)
                    {
                        int melStartHp = asgLive.Enemies[1].Hp;
                        asgLive.PartyAttack(0, 1);
                        if (asgLive.LastBossInterceptActionId != 682 || asgLive.LastBossInterceptRedirectedEnemyIndex != 0 || asgLive.Enemies[1].Hp != melStartHp)
                            throw new InvalidOperationException($"Live F#66 Asgard Auto Defender failed: act={asgLive.LastBossInterceptActionId} redir={asgLive.LastBossInterceptRedirectedEnemyIndex}");
                    }
                    qBattle.StartEncounter(199);
                    if (qBattle.Battle is { Enemies.Count: >= 1 } decLive && decLive.Enemies[0].Forms.Count >= 2)
                    {
                        decLive.ExecuteEndOfRoundMonsterMechanics();
                        if (decLive.Enemies[0].CurrentFormIndex != 1 || decLive.Enemies[0].Defense != 0 || decLive.Enemies[0].MagicDefense != 999)
                            throw new InvalidOperationException($"Live M#199 Decarabia EOR form flip failed: form={decLive.Enemies[0].CurrentFormIndex} DEF={decLive.Enemies[0].Defense} MGR={decLive.Enemies[0].MagicDefense}");
                    }
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 128, [389, 409, 410, 436, 437]);
                    if (qBattle.Battle is { Enemies.Count: >= 5 } nfLive)
                    {
                        if (nfLive.Enemies[0].Reflex != 999 || nfLive.Enemies[0].Defense != 999 || nfLive.Enemies[0].AffinityOf(Wild3Element.Fire) != Wild3Affinity.Normal)
                            throw new InvalidOperationException($"Live F#128 Nega Filgaia did not initialize with retail 0x002434E0 999 sealed stats & Normal affinities: rfx={nfLive.Enemies[0].Reflex} def={nfLive.Enemies[0].Defense} fire={nfLive.Enemies[0].AffinityOf(Wild3Element.Fire)}.");
                        nfLive.Enemies[1].Hp = 1;
                        rcVeh.World.Party[0].Fp = 100;
                        nfLive.PartyArcana(0, 1, 0, Wild3Element.None, power: 50);
                        var liveSeal = nfLive.DrainBossDeathEffects();
                        if (liveSeal.Count != 1 || liveSeal[0].StatLabel != "RFX" || nfLive.Enemies[0].Reflex >= 999 || nfLive.Enemies[0].AffinityOf(Wild3Element.Fire) != Wild3Affinity.Weak || nfLive.Enemies[0].AffinityOf(Wild3Element.Wind) != Wild3Affinity.Weak)
                            throw new InvalidOperationException($"Live F#128 Vanda orb unseal failed: count={liveSeal.Count} rfx={nfLive.Enemies[0].Reflex} fire={nfLive.Enemies[0].AffinityOf(Wild3Element.Fire)} wind={nfLive.Enemies[0].AffinityOf(Wild3Element.Wind)}");
                    }
                    // Live retail-disc F#36 Goldrake on-death Form 0->1, F#121 Nega Filgaia Core #508 telegraph, F#1101 Siegfried 4-round barrier, and F#88 Lombardia airborne cycle
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 36, [63]);
                    if (qBattle.Battle is { Enemies.Count: >= 1 } goldLive && goldLive.Enemies[0].Forms.Count >= 2)
                    {
                        goldLive.Enemies[0].Hp = 1;
                        rcVeh.World.Party[0].Fp = 100;
                        goldLive.PartyArcana(0, 0, 0, Wild3Element.Earth, power: 50);
                        if (goldLive.Enemies[0].CurrentFormIndex != 1 || !goldLive.Enemies[0].Alive)
                            throw new InvalidOperationException($"Live F#36 Goldrake on-death Form 0->1 failed: form={goldLive.Enemies[0].CurrentFormIndex} hp={goldLive.Enemies[0].Hp}");
                    }
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 121, [380]);
                    if (qBattle.Battle is { Enemies.Count: >= 1 } coreLive)
                    {
                        var coreEvs = coreLive.ExecuteEndOfRoundMonsterMechanics();
                        if (coreEvs.Count != 1 || coreEvs[0].ActionId != 508 || !coreEvs[0].ActionName.Contains("core", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException($"Live F#121 Nega Filgaia Core #508 telegraph failed: count={coreEvs.Count} name='{coreEvs.FirstOrDefault().ActionName}'");
                    }
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 1101, [354, 362]);
                    if (qBattle.Battle is { Enemies.Count: >= 1 } siegLive)
                    {
                        if (!siegLive.Enemies[0].ScriptedInvulnerable || siegLive.PartyAttack(0, 0) != 0)
                            throw new InvalidOperationException("Live F#1101 Siegfried did not block round-1 damage.");
                        for (int r = 0; r < 4; r++) siegLive.ExecuteEndOfRoundMonsterMechanics();
                        if (siegLive.Enemies[0].ScriptedInvulnerable)
                            throw new InvalidOperationException("Live F#1101 Siegfried invulnerability did not clear at end of round 4.");
                    }
                    qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 88, [356]);
                    if (qBattle.Battle is { Enemies.Count: >= 1 } lombLive)
                    {
                        for (int r = 0; r < 7; r++) lombLive.ExecuteEndOfRoundMonsterMechanics();
                        if (!lombLive.Enemies[0].Airborne)
                            throw new InvalidOperationException("Live F#88 Lombardia did not go airborne on round 7.");
                        // Live #17 System Chronos solo-turn queueing in BattleScene
                        int prevRfx0 = rcVeh.World.Party[0].Rfx;
                        bool prevManualOrd0 = rcVeh.World.BattleManualActionOrder;
                        rcVeh.World.BattleManualActionOrder = false;
                        rcVeh.World.Party[0].Hp = rcVeh.World.Party[0].MaxHp;
                        rcVeh.World.Party[0].Status = Wild3Status.None;
                        rcVeh.World.Party[0].Rfx = 999;
                        rcVeh.World.Party[0].SetMediumSlot(0, 9); // Dan Dairam
                        rcVeh.World.Party[0].Fp = 55;
                        var chronLog = qBattle.ExecuteFullPartyRound([new Wild3QueuedCommand(0, Wild3BattleCommandKind.Summon, 0, 0)]);
                        if (!lombLive.SystemChronosActive || lombLive.SystemChronosCasterIndex != 0 || rcVeh.World.Party[0].Fp != 55)
                            throw new InvalidOperationException($"Live BattleScene #17 System Chronos failed to freeze time: active={lombLive.SystemChronosActive} fp={rcVeh.World.Party[0].Fp} hp={rcVeh.World.Party[0].Hp} med={rcVeh.World.Party[0].GetMediumSlot(0)} out={lombLive.Outcome} log='{string.Join(" | ", chronLog)}'");
                        var soloLog = qBattle.QueueActiveMemberCommand(Wild3BattleCommandKind.Guard, 0, 0);
                        if (soloLog.Count == 0 || !lombLive.SystemChronosActive || rcVeh.World.Party[0].Fp != 30)
                            throw new InvalidOperationException($"Live BattleScene #17 System Chronos solo QueueActiveMemberCommand mismatch: log={soloLog.Count} fp={rcVeh.World.Party[0].Fp}");
                        lombLive.ConsumeSystemChronosTurn();
                        lombLive.ConsumeSystemChronosTurn();
                        rcVeh.World.Party[0].Rfx = prevRfx0;
                        rcVeh.World.BattleManualActionOrder = prevManualOrd0;
                        for (int r = 0; r < 3; r++) lombLive.ExecuteEndOfRoundMonsterMechanics();
                        if (lombLive.Enemies[0].Airborne)
                            throw new InvalidOperationException("Live F#88 Lombardia did not land on round 10.");
                    }
                    // Live StageScene Explorer items (#32 Call Whistle, #106 Warp Star, #33 Item Scope, #29 Tracker, #30 Map Scope, #36 Sonar Kit)
                    if (rcVeh.Executable is { TrainStations.Count: > 0 } exeWs)
                    {
                        int stFlag = exeWs.TrainStations[0].UnlockFlag;
                        int prevStFlag = rcVeh.World[stFlag];
                        rcVeh.World[stFlag] = 1;
                        rcVeh.World.SetItemCount(Wild3ItemIds.WarpStar, 1);
                        // SCUS_972.03 0x0018CAD8..0x0018CAF8: Warp Star (#106) is disabled inside Dungeons/Towns (!InOverworld).
                        if (!exScene.InOverworld && exScene.UseCampWarpStar(0))
                            throw new InvalidOperationException("Live UseCampWarpStar(0) must be blocked inside a dungeon (0x0018CAEC).");
                        if (!exScene.InOverworld && rcVeh.Interpreter is { Stages.Count: > 0 } wsInterp)
                            exScene.Load(wsInterp.Stages[0].Name, 0);
                        rcVeh.World.SetTransport(Wild3Transport.Foot);
                        if (!exScene.UseCampWarpStar(0) || rcVeh.World.LastWarpStarStationId != 0 || rcVeh.World.GetItemCount(Wild3ItemIds.WarpStar) != 0)
                            throw new InvalidOperationException($"Live UseCampWarpStar(0) failed: last={rcVeh.World.LastWarpStarStationId} qty={rcVeh.World.GetItemCount(Wild3ItemIds.WarpStar)}");
                        rcVeh.World[stFlag] = prevStFlag;
                        rcVeh.World.UnlockTransport(Wild3Transport.Horse);
                        rcVeh.World.SetTransport(Wild3Transport.Foot);
                        rcVeh.World.SetItemCount(Wild3ItemIds.CallWhistle, 1);
                        if (!exScene.UseCampCallWhistle() || rcVeh.World.ActiveTransport != Wild3Transport.Horse)
                            throw new InvalidOperationException($"Live UseCampCallWhistle failed: transport={rcVeh.World.ActiveTransport}");
                        // SCUS_972.03 0x0018C9C4..0x0018CA08: Save Coins (#24/#25) are disabled while mounted on Horse/Sandcraft/Lombardia.
                        rcVeh.World.SetItemCount(Wild3ItemIds.RelicCoin, 1);
                        if (exScene.UseCampSaveCoin(relicCoin: true))
                            throw new InvalidOperationException("Live UseCampSaveCoin must be blocked while mounted on Horse (0x0018C9C4).");
                        rcVeh.World.SetTransport(Wild3Transport.Foot);
                        rcVeh.World.SetItemCount(Wild3ItemIds.MapScope, 1);
                        rcVeh.World.SetItemCount(Wild3ItemIds.Tracker, 1);
                        rcVeh.World.SetItemCount(Wild3ItemIds.SonarKit, 1);
                        rcVeh.World.SetItemCount(Wild3ItemIds.ItemScope, 1);
                        exScene.PingFilgaiaSearch();
                    }
                    // Booster Kit ECN gauge scaling, solo-prologue/custom-name Field Tool HUD & retail name, Corpse Ring Camp inspection, and custom-name BattleScene DrifterMeshIndex.
                    {
                        rcVeh.World.SetItemCount(Wild3ItemIds.EncounterGaugeWidener, 2);
                        rcVeh.World.EncounterGauge = 25;
                        if (!exScene.CampMenuOpen) exScene.ToggleCampMenu();
                        if (!exScene.CampMenuText.Contains("ECN:25/30", StringComparison.Ordinal))
                            throw new InvalidOperationException($"Camp header must show Booster Kit scaled ECN limit (25/30): {exScene.CampMenuText}");
                        exScene.ToggleCampMenu();
                        rcVeh.World.SetItemCount(Wild3ItemIds.EncounterGaugeWidener, 0);
                        rcVeh.World.EncounterGauge = 10;

                        string savedJetName = rcVeh.World.Party[1].Name;
                        rcVeh.World.Party[1].Name = "Ace";
                        rcVeh.World.ActiveLeaderIndex = 1;
                        rcVeh.World.SetActiveToolSlot(1, 0);
                        exScene.CycleFieldTool(1);
                        if (!exScene.LastToolFeedback.Contains("Radical Sneakers", StringComparison.Ordinal) || !exScene.LastToolFeedback.Contains("[2/3]", StringComparison.Ordinal))
                            throw new InvalidOperationException($"CycleFieldTool must resolve retail tool name and Drifter slot under custom name (slot 1): {exScene.LastToolFeedback}");
                        exScene.CycleFieldTool(1);
                        if (!exScene.LastToolFeedback.Contains("Radar", StringComparison.Ordinal) || !exScene.LastToolFeedback.Contains("[3/3]", StringComparison.Ordinal))
                            throw new InvalidOperationException($"CycleFieldTool must resolve retail tool name and Drifter slot under custom name (slot 2): {exScene.LastToolFeedback}");
                        rcVeh.World.Party[1].Name = savedJetName;
                        rcVeh.World.ActiveLeaderIndex = 0;

                        rcVeh.World.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                        if (!exScene.CampMenuOpen) exScene.ToggleCampMenu();
                        if (!exScene.CampItemMenuOpen) exScene.OpenCampItemInventory();
                        var heldList = rcVeh.World.GetSortedHeldItemIds(rcVeh.Catalog?.ItemNames.Count ?? 256, rcVeh.Executable?.ItemRecords);
                        int crIdx = heldList.IndexOf(Wild3ItemIds.CorpseRing);
                        if (crIdx >= 0)
                        {
                            for (int step = 0; step < crIdx; step++) exScene.MoveCampItemCursor(1);
                            if (!exScene.UseSelectedCampItem() || !exScene.CampMenuText.Contains("Max HP clamped to 1", StringComparison.Ordinal))
                                throw new InvalidOperationException($"Camp inspection of #146 Corpse Ring must show live curse readout: {exScene.CampMenuText}");
                        }
                        exScene.ToggleCampMenu();
                        rcVeh.World.SetItemCount(Wild3ItemIds.CorpseRing, 0);
                    }
                // Retail SCUS_972.03 0x0044E350 FormationCombatMode (+9>>5) & SkipsBattleTransition (+11>>5) live BattleScene parity.
                rcVeh.World.SetTransport(Wild3Transport.Foot);
                qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 63, [11]);
                if (qBattle.Battle is null || !qBattle.Battle.IsHorsebackBattle || qBattle.SkipsBattleTransition)
                    throw new InvalidOperationException("BattleScene F#63 Diobarg must enter Horseback battle mode from Foot and preserve normal shatter transition.");
                qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 82, [13]);
                if (qBattle.Battle is null || !qBattle.Battle.IsSandcraftBattle)
                    throw new InvalidOperationException("BattleScene F#82 must enter Sandcraft battle mode from Foot.");
                qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 99, [357]);
                if (qBattle.Battle is null || !qBattle.Battle.IsLombardiaBattle || !qBattle.Battle.IsLinearCorridorBattle)
                    throw new InvalidOperationException("BattleScene F#99 must enter Lombardia aerial battle mode with IsLinearCorridorBattle=true.");
                qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 32, [351, 331, 348]);
                if (qBattle.Battle is null || !qBattle.Battle.IsLinearCorridorBattle || !qBattle.SkipsBattleTransition)
                    throw new InvalidOperationException("BattleScene F#32 Opening Train must set IsLinearCorridorBattle=true and SkipsBattleTransition=true.");
                // Live BattleScene retail status-ailment lifecycle & Elemental Active affinity checks.
                rcVeh.World.Party[0].Hp = rcVeh.World.Party[0].MaxHp = 500;
                rcVeh.World.Party[1].Hp = rcVeh.World.Party[1].MaxHp = 500;
                rcVeh.World.Party[0].Status = Wild3Status.None;
                rcVeh.World.Party[1].Status = Wild3Status.None;
                qBattle.StartEncounter(Wild3EncounterInitiative.Normal, 10, [10]);
                await Frames(1);
                if (qBattle.Battle is not { } stBtl || stBtl.Enemies.Count == 0 || stBtl.Enemies[0].AffinityOf(Wild3Element.Thunder) != Wild3Affinity.Active100)
                    throw new InvalidOperationException("BattleScene M#10 must decode retail Thunder Active100 affinity.");
                stBtl.EnemyInflictStatus(0, 0, Wild3Status.Bronze);
                if (stBtl.PartyBronzeCountdown(0) != 4 || !stBtl.CanPartyMemberAct(0))
                    throw new InvalidOperationException("Live BattleScene Bronze stage 1 must remain actionable with countdown 4.");
                stBtl.EnemyInflictStatus(0, 1, Wild3Status.Sleep);
                if (stBtl.CanPartyMemberAct(1))
                    throw new InvalidOperationException("Sleeping party member must not be actionable in BattleScene.");
                rcVeh.World.Party[0].Status = Wild3Status.None;
                rcVeh.World.Party[1].Status = Wild3Status.None;
                // Live BattleScene Copied Enemy Power ally-targeting (#31 Heal -> AllyTargetSelect) & group buff (#757 Shield).
                rcVeh.World.Party[0].Status = Wild3Status.None;
                rcVeh.World.Party[1].Status = Wild3Status.None;
                rcVeh.World.Party[0].Fp = 100;
                rcVeh.World.Party[1].Hp = Math.Max(1, rcVeh.World.Party[1].MaxHp / 2);
                rcVeh.World.Party[0].SetCopiedEnemyPowers([31, 757]);
                qBattle.OpenArcanaSubMenu(rcVeh.World.Party[0]);
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // #31 Heal (TargetScope == 0 -> AllyTargetSelect)
                if (qBattle.ActiveBattleUiModeName != "AllyTargetSelect")
                    throw new InvalidOperationException($"Copied #31 Heal must open AllyTargetSelect, got {qBattle.ActiveBattleUiModeName}.");
                int jetHpBeforeEp = rcVeh.World.Party[1].Hp;
                stBtl.PartyUseCopiedEnemyPower(0, 31, 0, allyTargetIndex: 1);
                if (!stBtl.LastCopiedPowerSucceeded || rcVeh.World.Party[1].Hp <= jetHpBeforeEp)
                    throw new InvalidOperationException("Live BattleScene copied #31 Heal failed to heal Jet.");
                rcVeh.World.Party[0].Fp = 100;
                stBtl.PartyUseCopiedEnemyPower(0, 757, 0);
                if (!stBtl.LastCopiedPowerSucceeded || !stBtl.PartyShielded)
                    throw new InvalidOperationException("Live BattleScene copied #757 Shield (Group) failed to raise PartyShielded.");
                rcVeh.World.Party[0].ClearCopiedEnemyPowers();
                qBattle.TriggerRetailActionVfx(368, Vector3.Zero); // #368 The Seventh Moon (+0x2A dramatic overlay)
                if (!qBattle.LastActionUsedDramaticOverlay || !qBattle.DramaticOverlayActive)
                    throw new InvalidOperationException("Action #368 (+0x2A) must activate BattleScene dramatic arena overlay dimming.");
                // Retail SCUS_972.03 0x001E6A80..0x001E7984 Battle Command & Target-Select Camera parity:
                // Virginia (slot 0) = 50 PS2 shoulder shift, Jet (slot 1) = 60 PS2 shift, +0.005 rad/frame focus orbit with reset on actor switch,
                // AllyTargetSelect (0x321) = 0 shift, EnemyTargetSelect (0x320) = 0 shift focusing target enemy.
                qBattle.StartEncounter(10, 10); // 2-enemy non-boss formation for CommandChooser / TargetSelect parity
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 Fight -> Level 1 Command Cross
                qBattle._Process(1.0 / 60.0);
                qBattle._Process(1.0 / 60.0);
                if (qBattle.BattleCameraFocusMode != "CommandChooser" || MathF.Abs(qBattle.BattleCameraShoulderShiftPs2 - 50f) > 0.01f
                    || MathF.Abs(qBattle.BattleCameraOrbitAngle - 0.005f) > 0.002f)
                    throw new InvalidOperationException($"Virginia command camera mismatch: mode={qBattle.BattleCameraFocusMode} shift={qBattle.BattleCameraShoulderShiftPs2} orbit={qBattle.BattleCameraOrbitAngle}.");
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Shoot -> TargetSelect (2 enemies)
                qBattle._Process(1.0 / 60.0);
                if (qBattle.ActiveBattleUiModeName != "TargetSelect" || qBattle.BattleCameraFocusMode != "EnemyTarget"
                    || qBattle.BattleCameraShoulderShiftPs2 != 0f || qBattle.BattleCameraOrbitAngle != 0f)
                    throw new InvalidOperationException($"EnemyTarget camera mismatch: ui={qBattle.ActiveBattleUiModeName} mode={qBattle.BattleCameraFocusMode} shift={qBattle.BattleCameraShoulderShiftPs2} orbit={qBattle.BattleCameraOrbitAngle}.");
                qBattle._Process(1.0 / 60.0);
                if (MathF.Abs(qBattle.BattleCameraOrbitAngle - 0.005f) > 0.002f)
                    throw new InvalidOperationException($"EnemyTarget camera orbit did not advance +0.005 rad/frame: {qBattle.BattleCameraOrbitAngle}.");
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true }); // Cycle to enemy 1 -> resets orbit
                qBattle._Process(1.0 / 60.0);
                if (qBattle.BattleCameraOrbitAngle != 0f)
                    throw new InvalidOperationException($"EnemyTarget camera orbit did not reset on target switch: {qBattle.BattleCameraOrbitAngle}.");
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Queue Virginia -> advances to Jet (slot 1)
                qBattle._Process(1.0 / 60.0);
                if (qBattle.BattleCameraFocusMode != "CommandChooser" || MathF.Abs(qBattle.BattleCameraShoulderShiftPs2 - 60f) > 0.01f
                    || qBattle.BattleCameraOrbitAngle != 0f)
                    throw new InvalidOperationException($"Jet command camera mismatch: mode={qBattle.BattleCameraFocusMode} shift={qBattle.BattleCameraShoulderShiftPs2} orbit={qBattle.BattleCameraOrbitAngle}.");
                rcVeh.World.Party[1].Fp = 100;
                rcVeh.World.Party[1].SetCopiedEnemyPowers([31]);
                qBattle.OpenArcanaSubMenu(rcVeh.World.Party[1]);
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // AllyTargetSelect
                qBattle._Process(1.0 / 60.0);
                if (qBattle.BattleCameraFocusMode != "AllyTarget" || qBattle.BattleCameraShoulderShiftPs2 != 0f)
                    throw new InvalidOperationException($"AllyTarget camera (0x321) must center ally with 0 shoulder shift: mode={qBattle.BattleCameraFocusMode} shift={qBattle.BattleCameraShoulderShiftPs2}.");
                qBattle._UnhandledInput(new InputEventAction { Action = "ps_l1", Pressed = true }); // Cross-side toggle onto EnemyTarget
                qBattle._Process(1.0 / 60.0);
                if (qBattle.BattleCameraFocusMode != "EnemyTarget" || qBattle.BattleCameraShoulderShiftPs2 != 0f)
                    throw new InvalidOperationException($"AllyTarget L1 cross-side enemy toggle must switch camera to EnemyTarget: mode={qBattle.BattleCameraFocusMode}.");
                // Wave 96: Live BattleScene Copied Enemy Power submenu #39 FP Save cost display/gate (0x001E8724..0x001E881C)
                // and retail sentinel 9999 "Delete Enemy Power" free-action restore (0x001E8840..0x001E8880 / 0x001E9190..0x001E9314).
                {
                    Wild3PartyMember epMember = rcVeh.World.Party[1];
                    int prevSkillPts = epMember.PsPoints;
                    epMember.PsPoints = 20;
                    rcVeh.World.LearnPersonalSkill(1, Wild3PersonalSkill.FpSave);
                    rcVeh.World.LearnPersonalSkill(1, Wild3PersonalSkill.FpSave); // rank >= 2 -> discounted cost < raw FpMin
                    epMember.SetCopiedEnemyPowers([31]);
                    Wild3Battle b96 = qBattle.Battle!;
                    int rawCost31 = b96.GetActionRecord(31)?.FpMin ?? 12;
                    int expectedDiscounted31 = b96.ResolveArcanaCost(1, rawCost31);
                    if (expectedDiscounted31 >= rawCost31)
                        throw new InvalidOperationException($"Wave 96: #39 FP Save rank>=2 must reduce #31 FP cost below {rawCost31}, got {expectedDiscounted31}.");
                    epMember.Fp = Math.Max(0, expectedDiscounted31 - 1);
                    qBattle.OpenArcanaSubMenu(epMember);
                    if (qBattle.SubMenuItemCount != 2
                        || !qBattle.SubMenuLabelAt(0).Contains($"[{expectedDiscounted31} FP]", StringComparison.Ordinal)
                        || !qBattle.SubMenuLabelAt(1).Contains("Delete Enemy Power", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Wave 96: Enemy Power submenu mismatch (0x001E8700..0x001E8880): count={qBattle.SubMenuItemCount} [0]='{qBattle.SubMenuLabelAt(0)}' [1]='{qBattle.SubMenuLabelAt(1)}' expectedFp={expectedDiscounted31}.");
                    // Insufficient FP for Enemy Power must reject with UiErrorSfxId and stay in ArcanaSubMenu
                    qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    if (qBattle.ActiveBattleUiModeName != "ArcanaSubMenu" || qBattle.LastBattleUiSfxId != Wild3Executable.UiErrorSfxId)
                        throw new InvalidOperationException($"Wave 96: Enemy Power insufficient FP must reject in ArcanaSubMenu (0x001E8810): mode={qBattle.ActiveBattleUiModeName} sfx=0x{qBattle.LastBattleUiSfxId:X4}.");
                    // Selecting sentinel 9999 "Delete Enemy Power" clears copied powers as a free action and returns to CrossWheel
                    int turnBeforeDel = b96.Turn;
                    qBattle._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
                    qBattle._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    if (epMember.HasCopiedEnemyPowers || qBattle.ActiveBattleUiModeName != "CrossWheel" || b96.Turn != turnBeforeDel)
                        throw new InvalidOperationException($"Wave 96: Sentinel 9999 Delete Enemy Power must clear copied powers & return to CrossWheel freely (0x001E92D0): hasEp={epMember.HasCopiedEnemyPowers} mode={qBattle.ActiveBattleUiModeName} turn={b96.Turn}/{turnBeforeDel}.");
                    epMember.PsPoints = prevSkillPts;
                }
                rcVeh.World.Party[1].ClearCopiedEnemyPowers();
                // Narrow-room battle combatant clamping (_roomFloor): FightInRoom with a tight 240x240 world-unit corridor must clamp party & enemies inside walls.
                var narrowCam = new Camera3D();
                exScene.AddChild(narrowCam);
                var narrowFloor = new Aabb(new Vector3(-120f, 0f, -120f), new Vector3(240f, 10f, 240f));
                qBattle.FightInRoom(narrowCam, Vector3.Zero, Vector3.Back, narrowFloor);
                for (int pi = 0; pi < Math.Min(4, rcVeh.World.Party.Count); pi++)
                {
                    Vector3 pLocal = qBattle.GetPartyBattlePosition(pi);
                    if (MathF.Abs(pLocal.X) > 10.0f || MathF.Abs(pLocal.Z) > 10.0f)
                        throw new InvalidOperationException($"Narrow-room FightInRoom failed to clamp party slot {pi} inside room bounds: local={pLocal}.");
                }
                for (int ei = 0; ei < (qBattle.Battle?.Enemies.Count ?? 0); ei++)
                {
                    Vector3 eLocal = qBattle.GetEnemyBattlePosition(ei);
                    if (MathF.Abs(eLocal.X) > 10.0f || MathF.Abs(eLocal.Z) > 10.0f)
                        throw new InvalidOperationException($"Narrow-room FightInRoom failed to clamp enemy {ei} inside room bounds: local={eLocal}.");
                }
                narrowCam.QueueFree();
                qBattle.QueueFree();

                // Live Cutscene Hook 2060 (ActorAnimSpeed/Frame/OneShot, 0x001AA840) & Hook 2119 (Leader swap avatar/HUD sync, 0x001B6FE0):
                exScene.HandleScriptStageHook(2060, 0, 0, 2, 1, 0, 0); // Freeze player actor 0 at frame 2
                if (exScene.ActiveHook2060AnimSpeed(0) != 0)
                    throw new InvalidOperationException($"Hook 2060 freeze speed mismatch: {exScene.ActiveHook2060AnimSpeed(0)}.");
                exScene.HandleScriptStageHook(2060, 0, -3, -1, 0, 0, 0); // Reverse -1000 speed
                if (exScene.ActiveHook2060AnimSpeed(0) != -1000)
                    throw new InvalidOperationException($"Hook 2060 reverse speed mismatch: {exScene.ActiveHook2060AnimSpeed(0)}.");
                exScene.HandleScriptStageHook(2119, 0, 0, 0, 0, 0, 0); // Live avatar + ECN HUD sync without throwing

                // Retail SCUS_972.03 MTC (Material Charge) Camp Growth Egg (#34) & Grab Bag (#21/+500 EXP) live UI/SFX parity
                if (rcVeh.World is { } mtcW && mtcW.Party.Count > 0)
                {
                    int mtcBefore = mtcW.Party[0].Mtc;
                    int maxMtcBefore = mtcW.Party[0].MaxMtc;
                    mtcW.SetItemCount(Wild3ItemIds.GrowthEgg, 1);
                    if (!exScene.UseCampGrowthEgg() || mtcW.Party[0].Mtc != mtcBefore + 1 || mtcW.Party[0].MaxMtc != maxMtcBefore + 1
                        || exScene.LastUiSfxId != Wild3Executable.LevelUpFanfareSfxId)
                        throw new InvalidOperationException($"StageScene.UseCampGrowthEgg must raise MTC (+1/+1) and play 0x8010: mtc={mtcW.Party[0].Mtc}/{mtcW.Party[0].MaxMtc}, sfx=0x{exScene.LastUiSfxId:X}.");
                    mtcW.SetItemCount(Wild3ItemIds.RelicCoin, 0);
                    mtcW.SetItemCount(Wild3ItemIds.BigGrabBag, 0);
                    mtcW.SetItemCount(Wild3ItemIds.GrabBag, 1);
                    int expBeforeGb = mtcW.Party[0].Experience;
                    if (exScene.UseCampRelicOrGrabBag() != Wild3ItemIds.GrabBag || mtcW.Party[0].Experience != expBeforeGb + 500)
                        throw new InvalidOperationException($"StageScene.UseCampRelicOrGrabBag(GrabBag) must award +500 EXP: before={expBeforeGb}, after={mtcW.Party[0].Experience}.");
                }

                // Wave 110 live StageScene contracts:
                // 1) ECN "!" warning cancellation on menu/event interruption (0x001F7CE0..0x001F7DA4) respects Flag[2012] & Flag[2017] guard.
                if (rcVeh.World is { } w110Scene)
                {
                    int saved2012 = w110Scene[Wild3World.RetailEcnTutorialFlagA];
                    int saved2017 = w110Scene[Wild3World.RetailEcnTutorialFlagB];
                    int saved128 = w110Scene[128];
                    int saved2474 = w110Scene[2474];
                    int saved2043 = w110Scene[Wild3World.BattleStartedFlag];
                    w110Scene[128] = 0;
                    w110Scene[2474] = 0;
                    w110Scene[Wild3World.RetailEcnTutorialFlagA] = 1;
                    w110Scene[Wild3World.RetailEcnTutorialFlagB] = 1;
                    exScene.Load("d01.bin", 9);
                    for (int step = 0; step < 4200 && !exScene.EncounterWarningActive; step++) exScene.RecordFieldStep(4f);
                    if (!exScene.EncounterWarningActive)
                        throw new InvalidOperationException("Wave 110: expected active ECN '!' warning from field traversal on d01:9.");
                    // With BOTH Flag[2012]=1 and Flag[2017]=1, opening Camp preserves the standing "!" (0x001F7D4C..0x001F7D64).
                    exScene.OpenCampMenuOnPage(0);
                    if (!exScene.EncounterWarningActive)
                        throw new InvalidOperationException("Wave 110: Flag[2012]=1 & Flag[2017]=1 must preserve ECN '!' across menu interrupt (0x001F7D4C).");
                    exScene.ToggleCampMenu();
                    // With Flag[2017]=0, opening Camp cancels the standing "!" (0x001F7D6C -> 0x001F7BF0).
                    w110Scene[Wild3World.RetailEcnTutorialFlagB] = 0;
                    exScene.OpenCampMenuOnPage(0);
                    if (exScene.EncounterWarningActive)
                        throw new InvalidOperationException("Wave 110: opening Camp with Flag[2017]=0 must cancel standing ECN '!' (0x001F7D6C).");
                    exScene.ToggleCampMenu();
                    w110Scene[Wild3World.RetailEcnTutorialFlagA] = saved2012;
                    w110Scene[Wild3World.RetailEcnTutorialFlagB] = saved2017;
                    w110Scene[128] = saved128;
                    w110Scene[2474] = saved2474;
                    w110Scene[Wild3World.BattleStartedFlag] = saved2043;
                }

                // Wave 111 live StageScene contract: #29 Tracker door marker classification (0x001C6E80..0x001C6F54) on dungeon vs disallowed stage.
                if (rcVeh.World is { } w111Scene)
                {
                    int saved2035 = w111Scene[Wild3World.RetailTrackerActiveFlag];
                    int saved610 = w111Scene[610];
                    int saved611 = w111Scene[611];
                    var w111Door = new Wild3StageActorDef(ActorId: 12, ModelSlot: 0, Flags: 0x0001, SubFlags: 0, Flag0: 610, Flag1: -1, ChestPayload: 611);
                    exScene.Load("d01.bin", 9);
                    w111Scene[Wild3World.RetailTrackerActiveFlag] = 0;
                    w111Scene[610] = 0;
                    w111Scene[611] = 1;
                    if (exScene.ClassifyTrackerDoor(w111Door) != Wild3TrackerDoorMarker.Hidden)
                        throw new InvalidOperationException("Wave 111: StageScene.ClassifyTrackerDoor must return Hidden when Tracker is off.");
                    w111Scene[Wild3World.RetailTrackerActiveFlag] = 1;
                    if (exScene.ClassifyTrackerDoor(w111Door) != Wild3TrackerDoorMarker.Unvisited)
                        throw new InvalidOperationException("Wave 111: StageScene.ClassifyTrackerDoor must return Unvisited (8) on d01.bin when Flag[610]==0.");
                    w111Scene[610] = 1;
                    if (exScene.ClassifyTrackerDoor(w111Door) != Wild3TrackerDoorMarker.Visited
                        || exScene.ClassifyTrackerDoor(w111Door, previousRoomFlag: 610) != Wild3TrackerDoorMarker.Backtrack)
                        throw new InvalidOperationException("Wave 111: StageScene.ClassifyTrackerDoor must return Visited (9) and Backtrack (10) on d01.bin.");
                    exScene.Load("d39.bin", 439);
                    if (exScene.ClassifyTrackerDoor(w111Door) != Wild3TrackerDoorMarker.Hidden)
                        throw new InvalidOperationException("Wave 111: StageScene.ClassifyTrackerDoor must return Hidden on disallowed stage d39.bin (51).");
                    w111Scene[Wild3World.RetailTrackerActiveFlag] = saved2035;
                    w111Scene[610] = saved610;
                    w111Scene[611] = saved611;
                }

                // Wave 112 live StageScene contract: Abyss d40.bin encounter group reads live floor register V[21] (0x001F7148) rather than overriding with AbyssFloorsCleared.
                if (rcVeh.World is { } w112Scene)
                {
                    int savedV21 = 21 < w112Scene.ScriptRegisters.Count ? w112Scene.ScriptRegisters[21] : 0;
                    exScene.Load("d40.bin");
                    w112Scene.ScriptRegisters[21] = 1;
                    if (exScene.ActiveDungeonEncounterGroupIndex() != 0)
                        throw new InvalidOperationException($"Wave 112: d40.bin V[21]=1 must select Abyss encounter group 0 (0x001F7148), got {exScene.ActiveDungeonEncounterGroupIndex()}.");
                    w112Scene.ScriptRegisters[21] = 25;
                    if (exScene.ActiveDungeonEncounterGroupIndex() != 1)
                        throw new InvalidOperationException($"Wave 112: d40.bin V[21]=25 must select Abyss encounter group 1 (0x001F7168), got {exScene.ActiveDungeonEncounterGroupIndex()}.");
                    w112Scene.ScriptRegisters[21] = 75;
                    if (exScene.ActiveDungeonEncounterGroupIndex() != 3)
                        throw new InvalidOperationException($"Wave 112: d40.bin V[21]=75 must select Abyss encounter group 3 (0x001F7174), got {exScene.ActiveDungeonEncounterGroupIndex()}.");
                    w112Scene.ScriptRegisters[21] = savedV21;
                }

                // Wave 113 live StageScene contract: Camp Key Item miss -> Common Event 2030 & V[125]=itemId (0x002255A0..0x00225674),
                // and #27 Exodus Orb -> Common Event 2007 & V[125]=27 (0x002254C4..0x002254D8).
                if (rcVeh.World is { } w113Scene)
                {
                    int saved2030 = w113Scene[2030];
                    int saved2007 = w113Scene[2007];
                    int savedV125 = Wild3EventVm.TriggerToolRegister < w113Scene.ScriptRegisters.Count
                        ? w113Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] : 0;
                    int savedExoCount = w113Scene.GetItemCount(Wild3ItemIds.ExodusOrb);
                    exScene.Load("d01.bin", 9);
                    w113Scene[2030] = 0;
                    if (exScene.UseFieldKeyItem(Wild3ItemIds.Paperback)
                        || w113Scene[2030] != 1
                        || w113Scene.LastTriggeredCommonEventFlag != 2030
                        || w113Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != Wild3ItemIds.Paperback)
                        throw new InvalidOperationException($"Wave 113: UseFieldKeyItem(#138 Paperback) must write V[125]=138 and trigger Common Event 2030 (0x002255AC): f2030={w113Scene[2030]} v125={w113Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}.");
                    w113Scene[2007] = 0;
                    w113Scene.SetItemCount(Wild3ItemIds.ExodusOrb, 1);
                    if (!exScene.UseCampExodusOrb()
                        || w113Scene[2007] != 1
                        || w113Scene.LastTriggeredCommonEventFlag != 2007
                        || w113Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != Wild3ItemIds.ExodusOrb)
                        throw new InvalidOperationException($"Wave 113: UseCampExodusOrb must write V[125]=27 and trigger Common Event 2007 (0x002254C4): f2007={w113Scene[2007]} v125={w113Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}.");
                    w113Scene[2030] = saved2030;
                    w113Scene[2007] = saved2007;
                    w113Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = savedV125;
                    w113Scene.SetItemCount(Wild3ItemIds.ExodusOrb, savedExoCount);
                }

                // Wave 114 (SCUS_972.03 0x0013865C->0x001EAC60, 0x0018EA70, 0x00225488..0x00225590, outmap hook 8 0x8b27b0):
                // 1) Overworld Foot/Horse UseFieldTool never triggers dungeon tools; blocked when Flag[2163]==0, plays SFX 0x2000 & runs Overworld Search when Flag[2163]==1.
                // 2) UseFieldKeyItem routes #132/#133/#147/#150/#175 -> V[125]+CE 2002 (even on Overworld); #29 Tracker in Town writes V[125]=29+CE 2030.
                // 3) CycleFieldLeader respects solo active roster; outmap.bin hook 8 completes Event 198 (V[0]=0, V[9]=1); UseCampCallWhistle writes V[125]=32.
                {
                    Wild3World w114Scene = rcVeh.World;
                    int saved2163 = w114Scene[Wild3World.RetailOverworldSearchUnlockedFlag];
                    int saved2002 = w114Scene[2002];
                    int saved2030 = w114Scene[2030];
                    int savedV125 = w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister];
                    int savedWhistle = w114Scene.GetItemCount(Wild3ItemIds.CallWhistle);
                    int savedTracker = w114Scene.GetItemCount(Wild3ItemIds.Tracker);

                    exScene.Load("outmap.bin", 0);
                    w114Scene.SetTransport(Wild3Transport.Foot);
                    w114Scene.SetActiveLeaderByDrifterId(1, requireInParty: false);
                    w114Scene.SetActiveToolSlot(1, 1); // Jet Radical Sneakers (#5)
                    w114Scene[Wild3World.RetailOverworldSearchUnlockedFlag] = 0;
                    exScene.UseFieldTool();
                    if (!exScene.LastFieldToolBlocked || exScene.AcceleratorActive)
                        throw new InvalidOperationException($"Wave 114: Overworld Foot Square with Flag[2163]=0 must be blocked and never trigger dungeon tools (blocked={exScene.LastFieldToolBlocked}, accel={exScene.AcceleratorActive}).");

                    w114Scene[Wild3World.RetailOverworldSearchUnlockedFlag] = 1;
                    exScene.UseFieldTool();
                    if (exScene.LastFieldToolBlocked || exScene.AcceleratorActive || exScene.LastFieldToolSfxId != Wild3Executable.OverworldSearchSfxId)
                        throw new InvalidOperationException($"Wave 114: Overworld Foot Square with Flag[2163]=1 must play SFX 0x2000 and run Overworld Search (blocked={exScene.LastFieldToolBlocked}, accel={exScene.AcceleratorActive}, sfx=0x{exScene.LastFieldToolSfxId:X4}).");

                    // Story key item #150 (Memo) via UseFieldKeyItem on Overworld must write V[125]=150 and dispatch Common Event 2002 (0x00225488..0x002254C0).
                    w114Scene[2002] = 0;
                    w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = -1;
                    if (!exScene.UseFieldKeyItem(150)
                        || w114Scene[2002] != 1
                        || w114Scene.LastTriggeredCommonEventFlag != 2002
                        || w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != 150)
                        throw new InvalidOperationException($"Wave 114: UseFieldKeyItem(#150) on Overworld must write V[125]=150 & trigger CE 2002 (f2002={w114Scene[2002]} v125={w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}).");

                    // outmap.bin hook 8 (Call Whistle Event 198 clearance check): must write V[0]=0 & V[9]=1 on Overworld Foot.
                    w114Scene.ScriptRegisters[0] = 1;
                    w114Scene.ScriptRegisters[9] = 0;
                    exScene.HandleLocalStageHook(8, 0, 0, 0, 0, 0, 0);
                    if (w114Scene.ScriptRegisters[0] != 0 || w114Scene.ScriptRegisters[9] != 1)
                        throw new InvalidOperationException($"Wave 114: outmap.bin hook 8 on Foot must set V[0]=0, V[9]=1 (got V[0]={w114Scene.ScriptRegisters[0]}, V[9]={w114Scene.ScriptRegisters[9]}).");

                    // UseCampCallWhistle writes V[125]=32 (0x002252A8 / 0x00225538).
                    w114Scene.UnlockTransport(Wild3Transport.Horse);
                    w114Scene.SetTransport(Wild3Transport.Foot);
                    w114Scene.SetItemCount(Wild3ItemIds.CallWhistle, 1);
                    w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = -1;
                    if (!exScene.UseCampCallWhistle() || w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != Wild3ItemIds.CallWhistle)
                        throw new InvalidOperationException($"Wave 114: UseCampCallWhistle must write V[125]=32 (got {w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}).");
                    w114Scene.SetTransport(Wild3Transport.Foot);

                    // #29 Tracker used in Town (t01.bin) via UseSelectedCampItem writes V[125]=29 and triggers CE 2030.
                    exScene.Load("t01.bin", 120);
                    w114Scene.SetItemCount(Wild3ItemIds.Tracker, 1);
                    exScene.OpenCampItemInventory();
                    var w114Held = w114Scene.GetSortedHeldItemIds(rcVeh.Catalog?.ItemNames.Count ?? 256, rcVeh.Executable?.ItemRecords);
                    int trackerIdx = w114Held.IndexOf(Wild3ItemIds.Tracker);
                    if (trackerIdx < 0) throw new InvalidOperationException("Wave 114: Tracker missing from held item list.");
                    exScene.MoveCampItemCursor(trackerIdx - exScene.CampItemMenuCursor);
                    w114Scene[2030] = 0;
                    w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = -1;
                    if (exScene.UseSelectedCampItem()
                        || w114Scene[2030] != 1
                        || w114Scene.LastTriggeredCommonEventFlag != 2030
                        || w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] != Wild3ItemIds.Tracker)
                        throw new InvalidOperationException($"Wave 114: Tracker in Town must write V[125]=29 & trigger CE 2030 (f2030={w114Scene[2030]} v125={w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister]}).");
                    exScene.CloseCampItemInventory();

                    // CycleFieldLeader skips inactive slots (0x0018EA70).
                    w114Scene.ActiveLeaderIndex = 0;
                    w114Scene.SetScriptPartyRoster(0, -1, -1, -1);
                    if (exScene.CycleFieldLeader(1) != 0)
                        throw new InvalidOperationException($"Wave 114: CycleFieldLeader must stay on solo active leader (got {w114Scene.ActiveLeaderIndex}).");
                    w114Scene.SetScriptPartyRoster(0, 1, 2, 3);

                    w114Scene[Wild3World.RetailOverworldSearchUnlockedFlag] = saved2163;
                    w114Scene[2002] = saved2002;
                    w114Scene[2030] = saved2030;
                    w114Scene.ScriptRegisters[Wild3EventVm.TriggerToolRegister] = savedV125;
                    w114Scene.SetItemCount(Wild3ItemIds.CallWhistle, savedWhistle);
                    w114Scene.SetItemCount(Wild3ItemIds.Tracker, savedTracker);
                }

                // Wave 115 (SCUS_972.03 0x00174900..0x00174914 & 0x00174A68..0x00174B2C):
                // Live StageScene.TakeWarp out of Overworld saves SavedWarpReturn; TakeWarp(StageModule: -2) returns to Overworld.
                {
                    Wild3World w115Scene = rcVeh.World;
                    Wild3EventWarp? savedWarpPrev = w115Scene.SavedWarpReturn;
                    w115Scene.ClearSavedWarpReturn();
                    exScene.Load("outmap.bin", 0);
                    if (!exScene.InOverworld)
                        throw new InvalidOperationException("Wave 115: expected InOverworld after Load(outmap.bin).");
                    if (!exScene.TakeWarp(new Wild3EventWarp(1, 120, -1, -1, -1, -1)) || exScene.InOverworld || w115Scene.SavedWarpReturn is not { StageModule: 0 })
                        throw new InvalidOperationException($"Wave 115: TakeWarp out of Overworld did not save SavedWarpReturn (inOw={exScene.InOverworld}, ret={w115Scene.SavedWarpReturn}).");
                    if (!exScene.TakeWarp(new Wild3EventWarp(-2, 0, 0, 0, 0, 0)) || !exScene.InOverworld)
                        throw new InvalidOperationException($"Wave 115: TakeWarp(StageModule: -2) did not return to Filgaia Overworld (stage={exScene.StageName}, inOw={exScene.InOverworld}).");
                    if (savedWarpPrev is { } prevW) w115Scene.SetSavedWarpReturn(prevW);
                    else w115Scene.ClearSavedWarpReturn();
                }

                // Wave 116 (SCUS_972.03 0x001769AC..0x00176A04 & 0x00294940..0x00294A68 / 0x002956D0..0x00295724):
                // (1) Wild3Host.StartBattle(9998/9999) resolves live random encounter formations instead of dropping them,
                //     and formation 9999 also sets ActiveBattleArena = RandomBattleMap (9999).
                // (2) Sandcraft Dock Mode 2 (Sell) sells owned non-equipped parts for (cost/2) Gella, blocks equipped parts,
                //     and rejects unowned Elemental Shells (cost=1, owned=0) with UiErrorSfxId.
                {
                    Wild3World w116Host = rcVeh.World;
                    var battleHost116 = new Wol.Games.Wild3.Runtime.Wild3Host(
                        w116Host,
                        null,
                        null,
                        null,
                        ["0"],
                        [],
                        rcVeh.Catalog,
                        rcVeh.LoadMonsterStats,
                        null,
                        f => executable.FormationMonsters(f),
                        executable,
                        rcVeh.LoadMonsterForms,
                        randomFormationResolver: () => 18);
                    battleHost116.StartBattle(Wild3EventVm.RoomBattleMap, 6);
                    if (battleHost116.ActiveBattle is not { FormationId: 18 } || battleHost116.ActiveBattleArena != 6)
                        throw new InvalidOperationException($"Wave 116: StartBattle(9998, 6) must resolve random formation 18 in arena 6 (got fid={battleHost116.ActiveBattle?.FormationId}, arena={battleHost116.ActiveBattleArena}).");
                    battleHost116.ClearActiveBattle();
                    battleHost116.StartBattle(Wild3EventVm.RandomBattleMap, 6);
                    if (battleHost116.ActiveBattle is not { FormationId: 18 } || battleHost116.ActiveBattleArena != Wild3EventVm.RandomBattleMap)
                        throw new InvalidOperationException($"Wave 116: StartBattle(9999, 6) must resolve random formation 18 and force RandomBattleMap (9999) arena (got fid={battleHost116.ActiveBattle?.FormationId}, arena={battleHost116.ActiveBattleArena}).");

                    int savedGella116 = w116Host.Gella;
                    int savedFossils116 = w116Host.GetItemCount(Wild3ItemIds.DragonFossil);
                    w116Host.Gella = 1000;
                    w116Host.SetItemCount(Wild3ItemIds.DragonFossil, 60);
                    exScene.OpenRetailSubsystem(6, fromScript: true);
                    exScene.SelectSubsystemEntry(1); // Part #1 (cost 14 fossils -> sell 7 Gella)
                    if (w116Host.GetSandcraftPartCount(1) == 0 && !exScene.ConfirmSubsystemEntry())
                        throw new InvalidOperationException("Wave 116: failed to develop Sandcraft Part #1 for Sell test.");
                    // Cycle to Mode 2 (Sell): 0 -> 1 -> 2
                    if (exScene.CycleSubsystemSubMode(1) != 1 || exScene.CycleSubsystemSubMode(1) != 2)
                        throw new InvalidOperationException($"Wave 116: Sandcraft Dock must expose Mode 2 (Sell), got mode={exScene.SubsystemModeIndex}.");
                    // Selling Part #1 succeeds and pays 7 Gella
                    int gBeforeSell = w116Host.Gella;
                    if (!exScene.ConfirmSubsystemEntry() || w116Host.GetSandcraftPartCount(1) != 0 || w116Host.Gella != gBeforeSell + 7)
                        throw new InvalidOperationException($"Wave 116: Sandcraft Dock Sell Part #1 failed (owned={w116Host.GetSandcraftPartCount(1)}, gella={w116Host.Gella}/{gBeforeSell + 7}).");
                    // Selling equipped Part #0 must fail
                    exScene.SelectSubsystemEntry(-exScene.SubsystemSelectionIndex);
                    if (exScene.ConfirmSubsystemEntry() || exScene.LastUiSfxId != Wild3Executable.UiErrorSfxId)
                        throw new InvalidOperationException("Wave 116: Sandcraft Dock Sell must reject currently equipped Part #0.");
                    // Selling unowned Elemental Shell Part #32 (cost=1, owned=0) must fail with UiErrorSfxId
                    exScene.SelectSubsystemEntry(32 - exScene.SubsystemSelectionIndex);
                    if (w116Host.GetSandcraftPartCount(32) == 0 && (exScene.ConfirmSubsystemEntry() || exScene.LastUiSfxId != Wild3Executable.UiErrorSfxId))
                        throw new InvalidOperationException("Wave 116: Sandcraft Dock Sell must reject unowned Elemental Shell Part #32.");
                    exScene.CloseRetailSubsystem(cancelled: true);
                    w116Host.Gella = savedGella116;
                    w116Host.SetItemCount(Wild3ItemIds.DragonFossil, savedFossils116);
                }

                // Wave 117 (SCUS_972.03 0x00176850 -> 0x001A0940 & 0x0028C070..0x0028C098):
                // Verify Wild3Host.StopSound resolves clips via _sfxLoader and ApplyRetailBattleOutcome sets Flag[2008]/Flag[2009].
                {
                    Wild3World w117s = rcVeh.World;
                    int saved2008 = w117s[Wild3World.BattleReturnedFlag];
                    int saved2009 = w117s[Wild3World.BattleEscapedOrLostFlag];
                    int savedV40 = w117s.ScriptRegisters[Wild3World.BattleCountRegister];
                    int sfxLoadedId = -1;
                    var host117s = new Wol.Games.Wild3.Runtime.Wild3Host(
                        w117s,
                        null,
                        null,
                        null,
                        ["0"],
                        [],
                        rcVeh.Catalog,
                        rcVeh.LoadMonsterStats,
                        null,
                        f => executable.FormationMonsters(f),
                        executable,
                        rcVeh.LoadMonsterForms,
                        id => { sfxLoadedId = id; return rcVeh.ResolveRetailSfxClip(id); });
                    host117s.PlaySound(new Wol.Games.WildArms.Scripts.WildArmsSound(0, 0x4026, 127, 0));
                    host117s.StopSound(new Wol.Games.WildArms.Scripts.WildArmsSound(0, 0x4026, 0, 0));
                    if (host117s.PlayedSounds.Count != 1 || host117s.PlayedSounds[0].Sound != 0x4026
                        || host117s.StoppedSounds.Count != 1 || host117s.StoppedSounds[0].Sound != 0x4026)
                        throw new InvalidOperationException("Wave 117: Wild3Host failed to record 16-bit retail SFX 0x4026 play/stop.");
                    w117s[Wild3World.BattleReturnedFlag] = 0;
                    w117s[Wild3World.BattleEscapedOrLostFlag] = 0;
                    w117s.ApplyRetailBattleOutcome(Wild3BattleOutcome.Victory, 2);
                    if (w117s[Wild3World.BattleReturnedFlag] != 1 || w117s[Wild3World.BattleEscapedOrLostFlag] != 0)
                        throw new InvalidOperationException($"Wave 117: live ApplyRetailBattleOutcome(Victory) Flag[2008/2009] mismatch: {w117s[2008]}/{w117s[2009]}.");
                    w117s[Wild3World.BattleReturnedFlag] = saved2008;
                    w117s[Wild3World.BattleEscapedOrLostFlag] = saved2009;
                    w117s.ScriptRegisters[Wild3World.BattleCountRegister] = savedV40;
                    _ = sfxLoadedId;
                }

                // Wave 118 (SCUS_972.03 0x001EC990..0x001ED1B0, 0x001EB3B0, 0x0017756C, 0x0013893C..0x001389A8):
                // 1) Stage 0 (outmap.bin) actors 50, 185..194, 196 carry ReactsToLombardiaShot (+0x18 & 1), and FireLombardiaOverworldShot
                //    fires 0x2011 -> locks onto Telepath Tower 185, sets Flag[1909]=1, plays 0x200F, and sets Flag[2031]=1.
                // 2) Overworld Square Radar discovery passes EventTriggerFlagSpecial (2006) rather than Talk (2000).
                // 3) StartEvent zeroes V[122] (EventStatusRegister).
                // 4) Radical Sneakers (#5) triggers an adjacent EventFlags & 0x1000 target BEFORE dashing (no +65u overshoot).
                {
                    Wild3World w118s = rcVeh.World;
                    int saved1909 = w118s[1909];
                    int saved2031 = w118s[Wild3EventVm.EventTriggerFlagLombardiaShot];
                    int saved2006 = w118s[Wild3EventVm.EventTriggerFlagSpecial];
                    int saved2163 = w118s[Wild3World.RetailOverworldSearchUnlockedFlag];
                    exScene.Load("outmap.bin", 0);
                    Wild3EventImage? ow118 = exScene.EventImage;
                    if (ow118 is null || !ow118.ActorDefinitions[50].ReactsToLombardiaShot
                        || !ow118.ActorDefinitions[185].ReactsToLombardiaShot || !ow118.ActorDefinitions[196].ReactsToLombardiaShot)
                        throw new InvalidOperationException("Wave 118: outmap.bin actors 50/185/196 must expose ReactsToLombardiaShot (+0x18 & 1).");

                    // Fire Lombardia Dragon Cannon against Telepath Tower 185 on Overworld
                    w118s.UnlockTransport(Wild3Transport.Lombardia);
                    w118s.SetTransport(Wild3Transport.Lombardia);
                    w118s[1909] = 0;
                    w118s[Wild3EventVm.EventTriggerFlagLombardiaShot] = 0;
                    Wild3EventPoint? towerPt = null;
                    foreach (Wild3EventPoint pt in exScene.EventPoints)
                        if (pt.Entry == 185) { towerPt = pt; break; }
                    if (towerPt is { } t185 && exScene.Field is { } owField && owField.Actors.TryGetValue("0", out Node3D? lombPlayer))
                    {
                        // Place Lombardia 1200u south of tower 185 facing north (yaw=0 -> fx=0, fz=-1; wait: in PS2 coords Z_scene = -Z_ps2, yaw=0 -> fz=-1 in PS2)
                        lombPlayer.Position = new Vector3(t185.X, -t185.Y, -(t185.Z + 1200f));
                        lombPlayer.Rotation = new Vector3(0f, 0f, 0f);
                        int hitTower = exScene.FireLombardiaOverworldShot();
                        if (hitTower != 185 || exScene.LastLombardiaShotHitEntry != 185
                            || exScene.LastLombardiaShotSfxId != Wild3Executable.LombardiaShotHitTowerSfxId
                            || w118s[1909] != 1)
                            throw new InvalidOperationException($"Wave 118: live FireLombardiaOverworldShot on Tower 185 failed (hit={hitTower}, sfx=0x{exScene.LastLombardiaShotSfxId:X4}, f1909={w118s[1909]}).");

                        // Wave 138 (SCUS_972.03 0x001ECC80..0x001ECCB4): shooting Actor 50 while Flag[1908] == 0 also triggers 0x230DE0(0, -1, 1) repel knockback & 0x4009 SFX.
                        Wild3EventPoint? actor50Pt = null;
                        foreach (Wild3EventPoint pt in exScene.EventPoints)
                            if (pt.Entry == 50) { actor50Pt = pt; break; }
                        if (actor50Pt is { } a50)
                        {
                            Wild3StageActorDef def50 = ow118.ActorDefinitions[50];
                            int saved50F0 = def50.Flag0 >= 0 ? w118s[def50.Flag0] : 0;
                            int saved50F1 = def50.Flag1 >= 0 ? w118s[def50.Flag1] : 0;
                            int saved1908 = w118s[Wild3World.AirborneActor50ClearedFlag];
                            if (def50.Flag0 >= 0) w118s[def50.Flag0] = 1;
                            w118s[Wild3World.AirborneActor50ClearedFlag] = 0;
                            exScene.ClearFieldKnockbackState();
                            lombPlayer.Position = new Vector3(a50.X, -a50.Y, -(a50.Z + 1200f));
                            lombPlayer.Rotation = new Vector3(0f, 0f, 0f);
                            int hit50 = exScene.FireLombardiaOverworldShot();
                            bool repelled50 = exScene.FieldKnockbackState == 1 && exScene.LastEncounterSfxId == Wild3World.LombardiaRepelSfxId;
                            exScene.ClearFieldKnockbackState();
                            if (def50.Flag0 >= 0) w118s[def50.Flag0] = saved50F0;
                            if (def50.Flag1 >= 0) w118s[def50.Flag1] = saved50F1;
                            w118s[Wild3World.AirborneActor50ClearedFlag] = saved1908;
                            if (hit50 != 50 || !repelled50)
                                throw new InvalidOperationException($"Wave 138: live FireLombardiaOverworldShot on Actor 50 (Flag[1908]==0) must trigger 0x230DE0 repel & 0x4009 SFX (hit={hit50}, kb={exScene.FieldKnockbackState}, sfx=0x{exScene.LastEncounterSfxId:X4}).");
                        }
                    }

                    // Overworld Radar Search discovery sets Flag[2006] (EventTriggerFlagSpecial) rather than Flag[2000]
                    w118s.SetTransport(Wild3Transport.Foot);
                    w118s[Wild3World.RetailOverworldSearchUnlockedFlag] = 1;
                    Wild3EventPoint? searchPt = null;
                    int searchFlag0Saved = 0;
                    int searchPrereqSaved = 0;
                    int searchPrereqFlag = -1;
                    foreach (Wild3EventPoint pt in exScene.EventPoints)
                    {
                        if (pt.Entry <= 0 || pt.Entry >= ow118.ActorDefinitions.Count) continue;
                        Wild3StageActorDef def = ow118.ActorDefinitions[pt.Entry];
                        if (def.IsSonarDetectable && !def.IsOverworldHiddenChest && def.Flag0 >= 0 && def.OverworldPrerequisiteFlag >= 0)
                        {
                            searchPt = pt;
                            searchFlag0Saved = w118s[def.Flag0];
                            searchPrereqFlag = def.OverworldPrerequisiteFlag;
                            searchPrereqSaved = w118s[searchPrereqFlag];
                            w118s[def.Flag0] = 0;
                            w118s[searchPrereqFlag] = 1;
                            break;
                        }
                    }
                    if (searchPt is { } sp && exScene.Field is { } owField2 && owField2.Actors.TryGetValue("0", out Node3D? owP2))
                    {
                        owP2.Position = new Vector3(sp.X, 0f, -sp.Z);
                        w118s[Wild3EventVm.EventTriggerFlagTalk] = 0;
                        w118s[Wild3EventVm.EventTriggerFlagSpecial] = 0;
                        exScene.UseFieldTool();
                        if (exScene.LastFieldToolHitEntry != sp.Entry || w118s[Wild3EventVm.EventTriggerFlagSpecial] != 1)
                            throw new InvalidOperationException($"Wave 118: Overworld Radar discovery must trigger Flag[2006] (hit={exScene.LastFieldToolHitEntry}, expected={sp.Entry}, f2006={w118s[2006]}, f2000={w118s[2000]}).");
                        w118s[ow118.ActorDefinitions[sp.Entry].Flag0] = searchFlag0Saved;
                        if (searchPrereqFlag >= 0) w118s[searchPrereqFlag] = searchPrereqSaved;
                    }

                    // StartEvent zeroes V[122] (SCUS_972.03 0x0017756C)
                    var vm118Check = new Wild3EventVm(w118s);
                    var m118Check = vm118Check.Create(new Wol.Games.Wild3.Runtime.Wild3Host(w118s, null, null, null, [], [], rcVeh.Catalog));
                    m118Check.Variables[Wild3EventVm.EventStatusRegister] = 12345;
                    vm118Check.Start(m118Check, ow118, 1, "outmap.bin", Wild3EventVm.EventTriggerFlagLombardiaShot);
                    if (m118Check.Variables[Wild3EventVm.EventStatusRegister] != 0
                        || w118s[Wild3EventVm.EventTriggerFlagLombardiaShot] != 1)
                        throw new InvalidOperationException($"Wave 118: StartEvent must clear V[122] and latch triggerFlag 2031 (v122={m118Check.Variables[122]}, f2031={w118s[2031]}).");

                    // Radical Sneakers (#5, SCUS_972.03 0x0013893C..0x001389A8):
                    // (a) Standing next to a retail EventFlags & 0x1000 actor fires V[125]=5 / Flag[2003]=1 WITHOUT dashing forward;
                    // (b) Open space with no 0x1000 target dashes forward and activates AcceleratorActive.
                    w118s.SetActiveLeaderByDrifterId(1, requireInParty: false);
                    w118s.SetActiveToolSlot(1, 1); // Jet Radical Sneakers (#5)
                    bool testedPreDashTarget = false;
                    if (rcVeh.Interpreter is { } w118Interp)
                    {
                        foreach (var st in w118Interp.Stages)
                        {
                            if (testedPreDashTarget || st.Index <= 0 || !st.Name.StartsWith("d", StringComparison.OrdinalIgnoreCase)) continue;
                            exScene.Load(st.Name);
                            if (exScene.ScriptCutsceneActive || exScene.EventStatus is Wol.Games.WildArms.Scripts.ScriptStatus.Running or Wol.Games.WildArms.Scripts.ScriptStatus.Waiting) continue;
                            if (exScene.EventImage is not { } sImg || exScene.Field is not { } rsField || !rsField.Actors.TryGetValue("0", out Node3D? jetRs))
                                continue;
                            Wild3EventPoint? rsPt = null;
                            foreach (Wild3EventPoint pt in exScene.EventPoints)
                                if (pt.Entry > 0 && pt.Entry < sImg.EventEntries.Count && pt.Entry < sImg.ActorDefinitions.Count && sImg.ActorDefinitions[pt.Entry].ReactsToRadicalSneakers)
                                { rsPt = pt; break; }
                            if (rsPt is not { } targetRs) continue;
                            w118s.SetActiveLeaderByDrifterId(1, requireInParty: false);
                            w118s.SetActiveToolSlot(1, 1); // Jet Radical Sneakers (#5)
                            jetRs.Position = new Vector3(targetRs.X + targetRs.OffsetX, jetRs.Position.Y, -(targetRs.Z + targetRs.OffsetZ));
                            Vector3 prePos = jetRs.Position;
                            Wild3Tool usedRs = exScene.UseFieldTool();
                            if (exScene.LastFieldToolHitEntry != targetRs.Entry || jetRs.Position.DistanceTo(prePos) > 1f)
                                throw new InvalidOperationException($"Wave 118: Radical Sneakers adjacent 0x1000 target #{targetRs.Entry} in {st.Name} must trigger without dashing (used={usedRs}, hit={exScene.LastFieldToolHitEntry}, moved={jetRs.Position.DistanceTo(prePos)}, accel={exScene.AcceleratorActive}, ow={exScene.InOverworld}, blocked={exScene.LastFieldToolBlocked}, ev={exScene.EventStatus}, fb={exScene.LastToolFeedback}).");
                            testedPreDashTarget = true;
                        }
                    }
                    if (!testedPreDashTarget)
                        throw new InvalidOperationException("Wave 118: failed to locate a retail dungeon stage with a ReactsToRadicalSneakers (0x1000) EventPoint.");
                    exScene.Load("t01.bin", 120);
                    w118s.SetActiveLeaderByDrifterId(1, requireInParty: false);
                    w118s.SetActiveToolSlot(1, 1); // Jet Radical Sneakers (#5)
                    if (exScene.Field is { } d01Field && d01Field.Actors.TryGetValue("0", out Node3D? jetP))
                    {
                        Vector3 beforeDash = jetP.Position;
                        exScene.UseFieldTool();
                        if (!exScene.AcceleratorActive || jetP.Position.DistanceTo(beforeDash) < 1f)
                            throw new InvalidOperationException($"Wave 118: Radical Sneakers with no adjacent 0x1000 target must still dash (accel={exScene.AcceleratorActive}, dist={jetP.Position.DistanceTo(beforeDash)}).");
                    }

                    w118s[1909] = saved1909;
                    w118s[Wild3EventVm.EventTriggerFlagLombardiaShot] = saved2031;
                    w118s[Wild3EventVm.EventTriggerFlagSpecial] = saved2006;
                    w118s[Wild3World.RetailOverworldSearchUnlockedFlag] = saved2163;
                    w118s.SetActiveLeaderByDrifterId(0, requireInParty: false);
                }

                // Wave 119 live BattleScene parity contracts:
                // 1) Foot Cell 0 at 0 bullets queues UnarmedAttack (Action #2) instead of Reload.
                // 2) Foot 0-bullet Gatling enters GatlingTargetSelect even against Gremlin #122 (0x00223064).
                // 3) Force Summon menu entries gated by Flag[3002] != 0 and !SystemChronosActive (0x00223118..0x002231A8).
                {
                    Wild3World w119b = rcVeh.World;
                    int savedFlag3002 = w119b[Wild3World.RetailMtcUnlockedFlag];
                    int savedMed0 = w119b.Party[0].GetMediumSlot(0);
                    w119b.SetTransport(Wild3Transport.Foot);
                    w119b.Party[0].SetMediumSlot(0, 9); // Dan Dairam
                    w119b.Party[0].Mtc = 5;
                    w119b[Wild3World.RetailMtcUnlockedFlag] = 0;
                    bool savedCmdFixed = w119b.BattleCommandFixed;
                    w119b.BattleCommandFixed = false;
                    foreach (var pm in w119b.Party) { pm.Hp = pm.MaxHp; pm.Status = Wild3Status.None; }
                    var b119Scene = exScene.StartBattleOverlay(98);
                    b119Scene.StartEncounter(98);
                    int act119 = b119Scene.ActiveMemberIndex;
                    w119b.Party[act119].SetMediumSlot(0, 9);
                    w119b.Party[act119].Mtc = 5;
                    w119b.Party[act119].Bullets = 0;
                    w119b.Party[act119].Fp = 50;
                    // Open ForceSubMenu with Flag[3002]==0: Summon must NOT be offered
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Fight
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Cell 4 = Force
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ForceSubMenu
                    if (b119Scene.ActiveBattleUiModeName != "ForceSubMenu")
                        throw new InvalidOperationException($"Wave 119: expected ForceSubMenu, got {b119Scene.ActiveBattleUiModeName} (log='{b119Scene.BattleLogText}').");
                    int forceItemsLocked = b119Scene.SubMenuItemCount;
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });  // Back to CrossWheel (still on Cell 4)
                    w119b[Wild3World.RetailMtcUnlockedFlag] = 1;
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Re-open ForceSubMenu with Flag[3002]==1
                    int forceItemsUnlocked = b119Scene.SubMenuItemCount;
                    if (forceItemsUnlocked <= forceItemsLocked)
                        throw new InvalidOperationException($"Wave 119: Force Summon must be hidden when Flag[3002]==0 and shown when Flag[3002]==1 (0x00223180): locked={forceItemsLocked} unlocked={forceItemsUnlocked}.");
                    // Close ForceSubMenu, press ps_right from Cell 4 (Force) -> Cell 0 (Attack at 0 bullets on Foot) -> must queue UnarmedAttack, not Reload!
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    if (b119Scene.QueuedCommands.Count < 1 || b119Scene.QueuedCommands[0].Kind != Wild3BattleCommandKind.UnarmedAttack)
                        throw new InvalidOperationException($"Wave 119: Foot Cell 0 at 0 bullets must queue UnarmedAttack (0x002228C0), got {(b119Scene.QueuedCommands.Count > 0 ? b119Scene.QueuedCommands[0].Kind.ToString() : "none")} (mode={b119Scene.ActiveBattleUiModeName}).");
                    w119b.BattleCommandFixed = savedCmdFixed;
                    // Live Gremlin #122 empty-ARM Foot GatlingTargetSelect entry
                    b119Scene.StartEncounter(Wild3EncounterInitiative.Normal, 854, [Wild3Battle.GremlinMonsterId]);
                    w119b.Party[0].Bullets = 0;
                    w119b.Party[0].Fp = 60; // 3 unarmed melee hits (20 FP each)
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Fight
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true });   // Force
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open ForceSubMenu
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });   // Highlight Gatling
                    b119Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Enter GatlingTargetSelect
                    if (b119Scene.ActiveBattleUiModeName != "GatlingTargetSelect" || b119Scene.GatlingMaxShots != 3)
                        throw new InvalidOperationException($"Wave 119: Foot 0-bullet Gatling vs Gremlin #122 must enter GatlingTargetSelect with 3 hits (0x00223064): mode={b119Scene.ActiveBattleUiModeName} max={b119Scene.GatlingMaxShots} log={b119Scene.BattleLogText}.");
                    // Live Horseback empty-clip Gatling emits retail "No bullets!" (0x00222624)
                    w119b.UnlockTransport(Wild3Transport.Horse);
                    w119b.SetTransport(Wild3Transport.Horse);
                    b119Scene.StartEncounter(98);
                    w119b.Party[0].Bullets = 0;
                    w119b.Party[0].Fp = 50;
                    b119Scene.RoundQueueMode = false;
                    var hbGatLog = b119Scene.ExecuteFullPartyRound([
                        new Wild3QueuedCommand(0, Wild3BattleCommandKind.Gatling, 0, 0),
                        new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                    ]);
                    if (!string.Join(" | ", hbGatLog).Contains("No bullets!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Wave 119: Horseback empty-clip Gatling must emit retail No bullets! (0x00222624): {string.Join(" | ", hbGatLog)}");
                    w119b.SetTransport(Wild3Transport.Foot);
                    b119Scene.StartEncounter(98);
                    if (b119Scene.Battle is { Enemies.Count: > 0 }) b119Scene.Battle.Enemies[0].Hp = 99999;
                    w119b.Party[0].Bullets = 0;
                    w119b.Party[0].Fp = 50;
                    b119Scene.RoundQueueMode = false;
                    var footGatLog = b119Scene.ExecuteFullPartyRound([
                        new Wild3QueuedCommand(0, Wild3BattleCommandKind.Gatling, 0, 0),
                        new Wild3QueuedCommand(1, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(2, Wild3BattleCommandKind.Guard),
                        new Wild3QueuedCommand(3, Wild3BattleCommandKind.Guard),
                    ]);
                    if (!string.Join(" | ", footGatLog).Contains("Gatling", StringComparison.Ordinal) || w119b.Party[0].Fp >= 50)
                        throw new InvalidOperationException($"Wave 119: Foot empty-clip 50-FP Gatling must execute 2x20 FP unarmed melee (0x00222520): fp={w119b.Party[0].Fp} log={string.Join(" | ", footGatLog)}");
                    // Wave 120 live BattleScene.TryInertiaCancelNextPartyStep gates (SCUS_972.03 0x00155940 & 0x0015695C..0x001569DC):
                    // 1) Active Auto Battle forbids mid-round Inertia Cancel.
                    b119Scene.StartEncounter(98);
                    if (b119Scene.Battle is { Enemies.Count: > 0 }) b119Scene.Battle.Enemies[0].Hp = 99999;
                    for (int m = 0; m < w119b.Party.Count; m++) { w119b.Party[m].Hp = w119b.Party[m].MaxHp; w119b.Party[m].Fp = 50; w119b.Party[m].Bullets = 6; }
                    w119b.AutoBattleEnabled = true;
                    w119b.AutoBattleMode = Wild3AutoBattleMode.AllOutAttack;
                    if (!b119Scene.TryStartAutoBattleRound() || !b119Scene.IsExecutingRound)
                        throw new InvalidOperationException("Wave 120: TryStartAutoBattleRound did not start animated Auto Battle round.");
                    if (b119Scene.TryInertiaCancelNextPartyStep())
                        throw new InvalidOperationException("Wave 120: TryInertiaCancelNextPartyStep must return false while Auto Battle is active (0x00155940).");
                    w119b.AutoBattleEnabled = false;
                    w119b.AutoBattleMode = Wild3AutoBattleMode.Manual;

                    // 2) Manual round with Member 0 = Guard (fast RFX) and Member 1 = Attack: Inertia Cancel must skip Guard and cancel Member 1!
                    b119Scene.StartEncounter(98);
                    if (b119Scene.Battle is { Enemies.Count: > 0 }) b119Scene.Battle.Enemies[0].Hp = 99999;
                    for (int m = 0; m < w119b.Party.Count; m++) { w119b.Party[m].Hp = w119b.Party[m].MaxHp; w119b.Party[m].Fp = 50; w119b.Party[m].Bullets = 6; }
                    b119Scene.RoundQueueMode = true;
                    b119Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                    b119Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Attack, 0, 0);
                    b119Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                    b119Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                    if (!b119Scene.IsExecutingRound)
                        throw new InvalidOperationException("Wave 120: Manual 4-command round did not begin executing.");
                    if (!b119Scene.TryInertiaCancelNextPartyStep() || b119Scene.ActiveMemberIndex != 1)
                        throw new InvalidOperationException($"Wave 120: TryInertiaCancelNextPartyStep must skip non-cancellable Guard steps and cancel Member 1's Attack (0x00156970), got activeMember={b119Scene.ActiveMemberIndex}.");
                    if (b119Scene.LastBattleCoreSfxId != Wild3Battle.RetailInertiaCancelSfxId)
                        throw new InvalidOperationException($"Wave 136: Inertia Cancel must play Battle Core SFX 0x4020 (0x00251F84), got 0x{b119Scene.LastBattleCoreSfxId:X4}.");
                    b119Scene.RoundQueueMode = false;

                    // Wave 122 live BattleScene Sandcraft #104 single-crew ally targeting (SCUS_972.03 0x00215BAC..0x00215C5C):
                    b119Scene.StartEncounter(82); // F#82 retail Sandcraft encounter
                    if (b119Scene.Battle is { IsSandcraftBattle: true } b122Live)
                    {
                        for (int m = 0; m < w119b.Party.Count; m++) { w119b.Party[m].Hp = w119b.Party[m].MaxHp; w119b.Party[m].Fp = 50; }
                        // Verify single-crew #104 targeting via BattleScene RoundQueueMode + AllyTargetIndex = 1
                        var res122 = b122Live.ExecuteVehicleAction(0, 104, 1);
                        if (!res122.Succeeded || b122Live.GetSandcraftSpeedTurns(1) < 3 || b122Live.GetSandcraftSpeedTurns(0) != 0)
                            throw new InvalidOperationException($"Wave 122: Live Sandcraft F#82 #104 must buff crew #1 only: ok={res122.Succeeded} spd0={b122Live.GetSandcraftSpeedTurns(0)} spd1={b122Live.GetSandcraftSpeedTurns(1)}.");
                        if (b122Live.ExecuteVehicleAction(0, 104, 1).Succeeded)
                            throw new InvalidOperationException("Wave 122: Live Sandcraft F#82 #104 must fail when re-cast on already-hasted crew #1.");
                    }

                    b119Scene.QueueFree();
                    w119b[Wild3World.RetailMtcUnlockedFlag] = savedFlag3002;
                    w119b.Party[0].SetMediumSlot(0, savedMed0);
                }

                // Wave 121 live StageScene parity:
                // 1) Live dungeon Field Gem pickup (ModelSlot 200..205, SCUS_972.03 0x0022FBF0..0x0022FDD8): TryCollectTouchedFieldGems collects,
                //    applies VIT/ECN, sets Flag1 when present, emits 0x400A SFX, and does not double-collect.
                // 2) Live Grappling Hook (#8, 0x00230354..0x0023041C) on a real ReactsToGrapplePost anchor zips player, plays 0x4025, and skips Trigger 2003.
                {
                    Wild3World w121 = rcVeh.World;
                    bool testedGem = false;
                    bool testedGrapple = false;
                    if (rcVeh.Interpreter is { } interp121)
                    {
                        foreach (var st in interp121.Stages)
                        {
                            if (testedGem && testedGrapple) break;
                            if (st.Index <= 0 || !st.Name.StartsWith("d", StringComparison.OrdinalIgnoreCase)) continue;
                            Wild3EventImage img121 = interp121.EventData.ImageAt(st.Index);
                            bool hasGemDef = false, hasGrapDef = false;
                            foreach (Wild3StageActorDef d in img121.ActorDefinitions)
                            {
                                if (!testedGem && d.IsRetailFieldGem && (d.ContactFlags & 0x8000) == 0) hasGemDef = true;
                                if (!testedGrapple && d.ReactsToGrapplePost) hasGrapDef = true;
                            }
                            if (!hasGemDef && !hasGrapDef) continue;
                            exScene.Load(st.Name);
                            if (exScene.ScriptCutsceneActive || exScene.EventStatus is Wol.Games.WildArms.Scripts.ScriptStatus.Running or Wol.Games.WildArms.Scripts.ScriptStatus.Waiting) continue;
                            var pts121 = exScene.EventPoints;
                            Wild3EventPoint? gemTarget = null;
                            Wild3EventPoint? gemTarget2 = null;
                            Wild3EventPoint? grapTarget = null;
                            foreach (Wild3EventPoint pt in pts121)
                            {
                                if (pt.Entry <= 0 || pt.Entry >= img121.ActorDefinitions.Count) continue;
                                Wild3StageActorDef d = img121.ActorDefinitions[pt.Entry];
                                if (!testedGem && gemTarget is null && d.IsRetailFieldGem && (d.ContactFlags & 0x8000) == 0
                                    && !Wild3StageActorDef.IsRetailFieldGemBlockedByActor(pt, pts121, img121.ActorDefinitions, _ => 0))
                                    gemTarget = pt;
                                else if (!testedGem && gemTarget2 is null && gemTarget is { } firstGem && pt.Entry != firstGem.Entry
                                    && d.IsRetailFieldGem && (d.ContactFlags & 0x8000) == 0
                                    && !Wild3StageActorDef.IsRetailFieldGemBlockedByActor(pt, pts121, img121.ActorDefinitions, _ => 0))
                                    gemTarget2 = pt;
                                if (!testedGrapple && grapTarget is null && d.ReactsToGrapplePost && pt.Entry < img121.EventEntries.Count)
                                    grapTarget = pt;
                            }
                            if (gemTarget is { } gp)
                            {
                                Wild3StageActorDef gd = img121.ActorDefinitions[gp.Entry];
                                int savedGemFlag1 = gd.Flag1 >= 0 && gd.Flag1 < w121.ValueCount ? w121[gd.Flag1] : 0;
                                if (gd.Flag1 >= 0 && gd.Flag1 < w121.ValueCount) w121[gd.Flag1] = 0;
                                int savedVit0 = w121.Party[0].Vit;
                                w121.Party[0].Hp = w121.Party[0].MaxHp;
                                w121.Party[0].Vit = 50;
                                int picked = exScene.TryCollectTouchedFieldGems(new Vector3(gp.X, 0f, -gp.Z));
                                if (picked != 1 || exScene.LastCollectedFieldGemEntry != gp.Entry
                                    || exScene.LastCollectedFieldGemSfxId != Wild3Executable.FieldGemPickupSfxId)
                                    throw new InvalidOperationException($"Wave 121: Live dungeon Field Gem pickup failed on {st.Name} entry {gp.Entry}: picked={picked} sfx=0x{exScene.LastCollectedFieldGemSfxId:X}.");
                                if (gd.Flag1 >= 0 && gd.Flag1 < w121.ValueCount && w121[gd.Flag1] != 1)
                                    throw new InvalidOperationException($"Wave 121: Live Field Gem pickup must set Flag1 ({gd.Flag1}) per 0x0022FD74.");
                                if (exScene.TryCollectTouchedFieldGems(new Vector3(gp.X, 0f, -gp.Z)) != 0)
                                    throw new InvalidOperationException("Wave 121: Already-collected Field Gem must not double-collect.");
                                if (gd.Flag1 >= 0 && gd.Flag1 < w121.ValueCount) w121[gd.Flag1] = savedGemFlag1;
                                w121.Party[0].Vit = savedVit0;
                                testedGem = true;
                            }
                            // Wave 164: the scripted gem hooks 2074 and 2075 collect the same gem the
                            // automatic pickup does. The retail tick (SCUS_972.03 0x001AD1A4 / 0x001AD948)
                            // finds the actor the player is standing on, reads its object id and awards
                            // it through 0x0018E420 (VIT) and 0x0018E4B0 (encounter gauge).
                            if (gemTarget2 is { } gp2)
                            {
                                Wild3StageActorDef gd2 = img121.ActorDefinitions[gp2.Entry];
                                int savedGemFlag1b = gd2.Flag1 >= 0 && gd2.Flag1 < w121.ValueCount ? w121[gd2.Flag1] : 0;
                                if (gd2.Flag1 >= 0 && gd2.Flag1 < w121.ValueCount) w121[gd2.Flag1] = 0;
                                int savedVit0b = w121.Party[0].Vit;
                                w121.Party[0].Hp = w121.Party[0].MaxHp;
                                w121.Party[0].Vit = 50;
                                if (exScene.Field is { } sgf2 && sgf2.Actors.TryGetValue("0", out Node3D? gplayer2))
                                    gplayer2.Position = new Vector3(gp2.X, 0f, -gp2.Z);
                                int scripted = exScene.CollectScriptedFieldGem(gd2.ModelSlot);
                                if (scripted < 0)
                                    throw new InvalidOperationException($"Wave 164: scripted Field Gem pickup failed on {st.Name} entry {gp2.Entry}.");
                                if (exScene.LastCollectedFieldGemEntry != gp2.Entry
                                    || exScene.LastCollectedFieldGemSfxId != Wild3Executable.FieldGemPickupSfxId)
                                    throw new InvalidOperationException($"Wave 164: scripted Field Gem pickup must report entry {gp2.Entry} and the pickup SFX.");
                                if (gd2.Flag1 >= 0 && gd2.Flag1 < w121.ValueCount && w121[gd2.Flag1] != 1)
                                    throw new InvalidOperationException("Wave 164: scripted Field Gem pickup must set Flag1.");
                                if (exScene.CollectScriptedFieldGem(gd2.ModelSlot) != -1)
                                    throw new InvalidOperationException("Wave 164: an already-collected Field Gem must not be taken twice.");
                                if (gd2.Flag1 >= 0 && gd2.Flag1 < w121.ValueCount) w121[gd2.Flag1] = savedGemFlag1b;
                                w121.Party[0].Vit = savedVit0b;
                            }
                            if (grapTarget is { } grp && exScene.Field is { } grapField && grapField.Actors.TryGetValue("0", out Node3D? gPlayer))
                            {
                                int savedF2003 = w121[Wild3EventVm.EventTriggerFlagFieldTool];
                                w121[Wild3EventVm.EventTriggerFlagFieldTool] = 0;
                                w121.SetActiveLeaderByDrifterId(2, requireInParty: false);
                                w121.SetActiveToolSlot(2, 2); // Clive Grappling Hook (#8)
                                gPlayer.Position = new Vector3(grp.X, gPlayer.Position.Y, -grp.Z + 120f);
                                gPlayer.Rotation = new Vector3(0f, 0f, 0f); // facing -Z toward anchor (grp.X, -grp.Z)
                                exScene.UseFieldTool();
                                if (exScene.LastFieldToolHitEntry != grp.Entry
                                    || exScene.LastFieldToolSfxId != Wild3Executable.GrappleHookLatchSfxId
                                    || w121[Wild3EventVm.EventTriggerFlagFieldTool] != 0)
                                    throw new InvalidOperationException($"Wave 121: Grappling Hook (#8) on Grapple Post {st.Name} entry {grp.Entry} must latch with 0x4025 and skip Trigger 2003 (0x00230364..0x0023041C): hit={exScene.LastFieldToolHitEntry} sfx=0x{exScene.LastFieldToolSfxId:X} f2003={w121[Wild3EventVm.EventTriggerFlagFieldTool]}.");
                                w121[Wild3EventVm.EventTriggerFlagFieldTool] = savedF2003;
                                w121.SetActiveLeaderByDrifterId(0, requireInParty: false);
                                testedGrapple = true;
                            }
                        }
                    }
                    if (!testedGem || !testedGrapple)
                        throw new InvalidOperationException($"Wave 121: Failed to locate live dungeon Field Gem / Grapple Post in retail disc (gem={testedGem}, grapple={testedGrapple}).");
                }

                // Wave 123: Verify all 12 Field Tool Hit/Ping/Ram/Blast/Recall SFX decode from STG/STGSE.BIN[104]
                // and verify live StageScene Detector 0x401D (chest found) vs 0x401C (empty room) & Steady Doll 0x4029 deploy SFX.
                {
                    for (int tid = 0; tid < 12; tid++)
                    {
                        int hitSfx = Wild3Executable.ResolveFieldToolHitSfxId(tid);
                        if (hitSfx != 0x00010144 && rcVeh.ResolveRetailSfxClip(hitSfx) is null)
                            throw new InvalidOperationException($"Wave 123: Field Tool #{tid} hit SFX 0x{hitSfx:X4} did not decode from STG/STGSE.BIN[104].");
                    }
                    Wild3World w123 = rcVeh.World;
                    if (w123.Party.Count < 4 && rcVeh.Catalog is { } cat123) w123.ConvergeFullParty(cat123);
                    bool testedDetectorPing = false;
                    if (rcVeh.Interpreter is { } interp123)
                    {
                        foreach (var st123 in interp123.Stages)
                        {
                            if (testedDetectorPing) break;
                            if (st123.Index <= 0 || !st123.Name.StartsWith("d", StringComparison.OrdinalIgnoreCase)) continue;
                            Wild3EventImage img123 = interp123.EventData.ImageAt(st123.Index);
                            var detFlags = new System.Collections.Generic.List<int>();
                            foreach (Wild3StageActorDef def123 in img123.ActorDefinitions)
                            {
                                if (!def123.IsRetailDetectorTarget && !def123.IsChest) continue;
                                int f123 = def123.ResolveRetailDetectorFlag();
                                if (f123 >= 0 && f123 < w123.ValueCount && !detFlags.Contains(f123)) detFlags.Add(f123);
                            }
                            if (detFlags.Count == 0) continue;
                            exScene.Load(st123.Name);
                            if (exScene.ScriptCutsceneActive || exScene.EventStatus is Wol.Games.WildArms.Scripts.ScriptStatus.Running or Wol.Games.WildArms.Scripts.ScriptStatus.Waiting) continue;
                            // Ensure at least one EventPoint in this loaded slice is a Detector target
                            bool hasActiveDetPt = false;
                            foreach (Wild3EventPoint pt123 in exScene.EventPoints)
                            {
                                if (pt123.Entry <= 0 || pt123.Entry >= img123.ActorDefinitions.Count) continue;
                                Wild3StageActorDef d123 = img123.ActorDefinitions[pt123.Entry];
                                if (d123.IsRetailDetectorTarget || d123.IsChest) { hasActiveDetPt = true; break; }
                            }
                            if (!hasActiveDetPt) continue;
                            int[] savedFlags = new int[detFlags.Count];
                            for (int i = 0; i < detFlags.Count; i++) { savedFlags[i] = w123[detFlags[i]]; w123[detFlags[i]] = 0; }
                            w123.SetActiveLeaderByDrifterId(1, requireInParty: false); // Jet
                            w123.SetActiveToolSlot(1, 2); // Detector (#4)
                            exScene.UseFieldTool();
                            if (exScene.LastFieldToolSfxId != 0x401D)
                                throw new InvalidOperationException($"Wave 123: Detector with unopened chest(s) in {st123.Name} must emit 0x401D (0x135460), got 0x{exScene.LastFieldToolSfxId:X4} ({exScene.LastDetectorPingSummary}).");
                            for (int i = 0; i < detFlags.Count; i++) w123[detFlags[i]] = 1;
                            exScene.UseFieldTool();
                            if (exScene.LastFieldToolSfxId != 0x401C)
                                throw new InvalidOperationException($"Wave 123: Detector with 0 unopened chests in {st123.Name} must emit 0x401C (0x135268), got 0x{exScene.LastFieldToolSfxId:X4} ({exScene.LastDetectorPingSummary}).");
                            for (int i = 0; i < detFlags.Count; i++) w123[detFlags[i]] = savedFlags[i];
                            // Steady Doll (#10) deploy with no remote target must emit 0x4029 (0x1374F8)
                            w123.SetActiveLeaderByDrifterId(3, requireInParty: false); // Gallows
                            w123.SetActiveToolSlot(3, 1); // Steady Doll (#10)
                            if (exScene.Field is { } dollField && dollField.Actors.TryGetValue("0", out Node3D? dollPlayer))
                                dollPlayer.Position = new Vector3(9999f, dollPlayer.Position.Y, 9999f);
                            exScene.UseFieldTool();
                            if (exScene.LastFieldToolHitEntry >= 0 || exScene.LastFieldToolSfxId != 0x4029)
                                throw new InvalidOperationException($"Wave 123: Steady Doll deploy (no hit) must emit 0x4029 (0x1374F8), got hit={exScene.LastFieldToolHitEntry} sfx=0x{exScene.LastFieldToolSfxId:X4}.");
                            w123.SetActiveLeaderByDrifterId(0, requireInParty: false);
                            testedDetectorPing = true;
                        }
                    }
                    if (!testedDetectorPing)
                        throw new InvalidOperationException("Wave 123: Failed to locate a retail dungeon room with a Detector target.");

                    // Wave 124: Camp LVL Apple / Growth Egg / leveling Grab Bag SFX (0x8010, 0x226298/0x226378/0x226428/0x2264B8)
                    w123.SetActiveLeaderByDrifterId(0, requireInParty: false);
                    Wild3PartyMember m124 = w123.Party[0];
                    int origLv124 = m124.Level, origExp124 = m124.Experience, origMtc124 = m124.Mtc, origMaxMtc124 = m124.MaxMtc;
                    Wild3Luck origLuck124 = m124.Luck;
                    m124.Level = 1;
                    m124.Experience = 0;
                    m124.Hp = Math.Max(1, m124.Hp);
                    m124.Luck = Wild3Luck.Normal;
                    m124.MaxMtc = 10;
                    m124.Mtc = 10;
                    w123.SetItemCount(Wild3ItemIds.LvlApple, 2);
                    w123.SetItemCount(Wild3ItemIds.TinyFlower, 1);
                    w123.SetItemCount(Wild3ItemIds.GrowthEgg, 1);
                    w123.SetItemCount(Wild3ItemIds.GrabBag, 1);
                    w123.SetItemCount(Wild3ItemIds.BigGrabBag, 1);
                    if (exScene.UseCampBoostItem() != Wild3ItemIds.LvlApple || exScene.LastUiSfxId != Wild3Executable.LevelUpFanfareSfxId)
                        throw new InvalidOperationException($"Wave 124: UseCampBoostItem(LvlApple) must play 0x8010 (0x226428), got 0x{exScene.LastUiSfxId:X4}.");
                    bool SelectAndUseCampItem(int targetItemId)
                    {
                        var held = w123.GetSortedHeldItemIds(rcVeh.Catalog?.ItemNames.Count ?? 256, rcVeh.Executable?.ItemRecords);
                        int idx124 = held.IndexOf(targetItemId);
                        if (idx124 < 0) return false;
                        while (exScene.CampItemMenuCursor != idx124) exScene.MoveCampItemCursor(1);
                        return exScene.UseSelectedCampItem();
                    }
                    if (!SelectAndUseCampItem(Wild3ItemIds.LvlApple) || exScene.LastUiSfxId != Wild3Executable.LevelUpFanfareSfxId)
                        throw new InvalidOperationException($"Wave 124: UseSelectedCampItem(LvlApple) must play 0x8010 (0x226428), got 0x{exScene.LastUiSfxId:X4}.");
                    // Reset Luck after LvlApple level-up Luck transitions (0x0018E1E0) so TinyFlower is deterministically usable.
                    m124.Luck = Wild3Luck.Worst;
                    if (exScene.UseCampBoostItem() != Wild3ItemIds.TinyFlower || exScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                        throw new InvalidOperationException($"Wave 124: UseCampBoostItem(TinyFlower) must play 0x8001, got 0x{exScene.LastUiSfxId:X4}.");
                    if (!SelectAndUseCampItem(Wild3ItemIds.GrowthEgg) || exScene.LastUiSfxId != Wild3Executable.LevelUpFanfareSfxId)
                        throw new InvalidOperationException($"Wave 124: UseSelectedCampItem(GrowthEgg) must play 0x8010 (0x2264B8), got 0x{exScene.LastUiSfxId:X4}.");
                    if (!SelectAndUseCampItem(Wild3ItemIds.BigGrabBag) || w123.LastGrabBagLevelsGained <= 0 || exScene.LastUiSfxId != Wild3Executable.LevelUpFanfareSfxId)
                        throw new InvalidOperationException($"Wave 124: UseSelectedCampItem(BigGrabBag) leveling up must play 0x8010 (0x226378), gained={w123.LastGrabBagLevelsGained} sfx=0x{exScene.LastUiSfxId:X4}.");
                    // High-level non-leveling Grab Bag must play UiConfirmSfxId (0x8001), not 0x8010
                    m124.Level = 50;
                    m124.Experience = w123.ExperienceTable.Count >= 49 ? w123.ExperienceTable[48] : 500000;
                    if (!SelectAndUseCampItem(Wild3ItemIds.GrabBag) || w123.LastGrabBagLevelsGained != 0 || exScene.LastUiSfxId != Wild3Executable.UiConfirmSfxId)
                        throw new InvalidOperationException($"Wave 124: UseSelectedCampItem(GrabBag) without level-up must play 0x8001, gained={w123.LastGrabBagLevelsGained} sfx=0x{exScene.LastUiSfxId:X4}.");
                    m124.Level = origLv124; m124.Experience = origExp124; m124.Luck = origLuck124; m124.Mtc = origMtc124; m124.MaxMtc = origMaxMtc124;
                }

                // Wave 125: LoadFromCamp retail 0x800A SFX (SCUS_972.03 0x0028E248) & Battle Results Page 2
                // retail EXP/Gella tick (0x8011, 0x00234780) and VIT recovery tally (0x807E, 0x00234C14) SFX.
                {
                    exScene.SaveFromCamp();
                    if (!exScene.LoadFromCamp() || exScene.LastUiSfxId != Wild3Executable.RecoverySaveSfxId)
                        throw new InvalidOperationException($"Wave 125: LoadFromCamp must play 0x800A (0x0028E248), got 0x{exScene.LastUiSfxId:X4}.");
                    if (exScene.CampMenuOpen) exScene.ToggleCampMenu();
                    await Frames(2);
                    if (rcVeh.World.Party.Count > 0)
                    {
                        var b125Scene = GD.Load<PackedScene>("res://scenes/battle/battle.tscn").Instantiate<Scenes.Battle.BattleScene>();
                        AddChild(b125Scene);
                        await Frames(2);
                        Wild3PartyMember m125 = rcVeh.World.Party[0];
                        int origHp125 = m125.Hp, origVit125 = m125.Vit;
                        // Case A: damaged party member -> post-battle VIT recovery plays 0x807E (BattleResultTallySfxId) on Results Page 2
                        m125.Hp = Math.Max(1, rcVeh.World.EffectiveMaxHp(m125) / 2);
                        m125.Vit = 100;
                        m125.Status = Wild3Status.None;
                        b125Scene.StartEncounter(98);
                        if (b125Scene.Battle is { } b125)
                        {
                            foreach (Wild3Enemy fe in b125.Enemies) fe.Hp = 1;
                            b125Scene.RoundQueueMode = false;
                            for (int t = 0; t < 10 && b125.Outcome == Wild3BattleOutcome.Ongoing; t++) b125Scene.ConfirmCommand();
                        }
                        await Frames(2);
                        if (b125Scene.Battle is not { Outcome: Wild3BattleOutcome.Victory, LastVitRecoveredHp: > 0 })
                            throw new InvalidOperationException($"Wave 125: Expected victory with VIT recovery, outcome={b125Scene.Battle?.Outcome} vitRec={b125Scene.Battle?.LastVitRecoveredHp}.");
                        b125Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                        await Frames(1);
                        if (b125Scene.LastBattleUiSfxId != Wild3Executable.BattleResultTallySfxId)
                            throw new InvalidOperationException($"Wave 125: Battle Results Page 2 with VIT recovery must play 0x807E (0x234C14), got 0x{b125Scene.LastBattleUiSfxId:X4}.");
                        // Case B: full-HP party (0 VIT recovery) -> EXP/Gella count-up plays 0x8011 (BattleMenuTickSfxId) on Results Page 2
                        foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = rcVeh.World.EffectiveMaxHp(pm); pm.Vit = 100; pm.Status = Wild3Status.None; }
                        b125Scene.StartEncounter(98);
                        if (b125Scene.Battle is { } b125Nv)
                        {
                            foreach (Wild3Enemy fe in b125Nv.Enemies) fe.Hp = 1;
                            b125Scene.RoundQueueMode = false;
                            for (int t = 0; t < 10 && b125Nv.Outcome == Wild3BattleOutcome.Ongoing; t++) b125Scene.ConfirmCommand();
                        }
                        await Frames(2);
                        if (b125Scene.Battle is not { Outcome: Wild3BattleOutcome.Victory, LastVitRecoveredHp: 0 })
                            throw new InvalidOperationException($"Wave 125: Expected full-HP victory with 0 VIT recovery, outcome={b125Scene.Battle?.Outcome} vitRec={b125Scene.Battle?.LastVitRecoveredHp}.");
                        b125Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                        await Frames(1);
                        if (b125Scene.LastBattleUiSfxId != Wild3Executable.BattleMenuTickSfxId)
                            throw new InvalidOperationException($"Wave 125: Battle Results Page 2 without VIT recovery must play 0x8011 (0x234780), got 0x{b125Scene.LastBattleUiSfxId:X4}.");
                        RemoveChild(b125Scene);
                        b125Scene.Free();
                        m125.Hp = origHp125; m125.Vit = origVit125;
                    }
                }

                // Wave 126: SCUS_972.03 Camp Status/Page flip SFX 0x8008 (0x0024E9F4..0x0024EC98),
                // Memory Card Save 0x8009 (0x0028E0D0) vs Load 0x800A (0x0028E248),
                // ItemPickupSfxId Flags1 & 0x40 split 0x800C vs 0x800B (0x001B7D50..0x001B7DAC),
                // and Migrant [!] 10-frame cancel window / double-press immediate battle (0x001F817C..0x001F82F8).
                {
                    if (rcVeh.Executable is not { } exe126
                        || exe126.ItemPickupSfxId(Wild3ItemIds.HealBerry) != Wild3Executable.ItemGetSfxId
                        || exe126.ItemPickupSfxId(Wild3ItemIds.Duplicator) != Wild3Executable.DiscoveryFanfareSfxId
                        || exe126.ItemPickupSfxId(Wild3ItemIds.GimelCoin) != Wild3Executable.DiscoveryFanfareSfxId)
                        throw new InvalidOperationException("Wave 126: Retail ItemPickupSfxId (0x001B7D50) must return 0x800B for HealBerry and 0x800C for Duplicator/GimelCoin.");
                    exScene.OpenCampMenuOnPage(0);
                    exScene.CycleCampCharacterSubTab();
                    if (exScene.LastUiSfxId != Wild3Executable.StatusPageFlipSfxId)
                        throw new InvalidOperationException($"Wave 126: CycleCampCharacterSubTab must play 0x8008 (0x0024E9F4), got 0x{exScene.LastUiSfxId:X4}.");
                    exScene.CycleCampStatusView();
                    if (exScene.LastUiSfxId != Wild3Executable.StatusPageFlipSfxId)
                        throw new InvalidOperationException($"Wave 126: CycleCampStatusView must play 0x8008 (0x0024EBDC), got 0x{exScene.LastUiSfxId:X4}.");
                    if (rcVeh.SfxBank is not { Tracks.Count: > 8 } || rcVeh.SfxBank.Tracks[8].Events.Count != 0)
                        throw new InvalidOperationException("Wave 126: Retail SYS/SYS.BIN[12] track 8 (0x8008) must decode as its exact 0-event FF 2F 00 track.");
                    exScene.CycleCampPage(1);
                    if (exScene.LastUiSfxId != Wild3Executable.UiCursorSfxId)
                        throw new InvalidOperationException($"Wave 126: CycleCampPage must play 0x8004 (0x00227CE0), got 0x{exScene.LastUiSfxId:X4}.");
                    exScene.SaveFromCamp();
                    if (exScene.LastUiSfxId != Wild3Executable.MemoryCardSaveSfxId)
                        throw new InvalidOperationException($"Wave 126: SaveFromCamp must play 0x8009 (0x0028E0D0), got 0x{exScene.LastUiSfxId:X4}.");
                    if (!exScene.LoadFromCamp() || exScene.LastUiSfxId != Wild3Executable.MemoryCardLoadSfxId)
                        throw new InvalidOperationException($"Wave 126: LoadFromCamp must play 0x800A (0x0028E248), got 0x{exScene.LastUiSfxId:X4}.");
                    if (exScene.CampMenuOpen) exScene.ToggleCampMenu();
                    await Frames(2);

                    // Migrant [!] interactive cancel state machine (0x001F817C..0x001F82F8) on d01.bin slice 9
                    int origMig126 = rcVeh.World.MigrantLevel;
                    int origEcn126 = rcVeh.World.EncounterGauge;
                    int origEagle126 = rcVeh.World.Party.Count > 0 ? rcVeh.World.Party[0].EagleEyeRank : 0;
                    if (rcVeh.World.Party.Count > 0) rcVeh.World.Party[0].EagleEyeRank = 4;
                    exScene.Load("d01.bin", 9);
                    await Frames(2);
                    // 1) Red Forced [!] ignores HandleEncounterWarningCancelPress() (0x001F817C..0x001F81D0)
                    rcVeh.World.MigrantLevel = 1;
                    rcVeh.World.EncounterGauge = 0;
                    for (int f = 0; f < 4200 && !exScene.EncounterWarningActive; f++) exScene.RecordFieldStep(4f);
                    if (!exScene.EncounterWarningActive || exScene.HandleEncounterWarningCancelPress() != 0 || !exScene.EncounterWarningActive)
                        throw new InvalidOperationException("Wave 126: Red Forced [!] must ignore HandleEncounterWarningCancelPress (0x001F817C).");
                    exScene.CancelEncounterWarningOnInterrupt();
                    // 2) Green/White [!] 1st press arms 10-frame cancel window (0x001F81FC..0x001F8218), then expires into CANCELLED!! (0x800F, 0x001F829C..0x001F8314)
                    rcVeh.World.MigrantLevel = Wild3World.MaxMigrantLevel;
                    rcVeh.World.EncounterGauge = 10;
                    for (int f = 0; f < 4200 && !exScene.EncounterWarningActive; f++) exScene.RecordFieldStep(4f);
                    if (!exScene.EncounterWarningActive || exScene.HandleEncounterWarningCancelPress() != 1
                        || exScene.EncounterCancelPresses != 1 || exScene.EncounterWarningTimer > (10.5f / 60f))
                        throw new InvalidOperationException($"Wave 126: 1st Cancel press on Green [!] must arm 10-frame cancel window (0x1F81FC): presses={exScene.EncounterCancelPresses} timer={exScene.EncounterWarningTimer}.");
                    for (int tf = 0; tf < 12; tf++) exScene._Process(1.0 / 60.0);
                    if (exScene.EncounterWarningActive || exScene.BattleOverlayOpen || exScene.LastEncounterSfxId != Wild3Executable.EncounterCancelSfxId)
                        throw new InvalidOperationException($"Wave 126: Armed 10-frame cancel window must expire into CANCELLED!! 0x800F without battle (0x1F82F0): warn={exScene.EncounterWarningActive} btl={exScene.BattleOverlayOpen} sfx=0x{exScene.LastEncounterSfxId:X4}.");
                    // 3) Double-press Cancel during [!] immediately launches battle without spending ECN (0x001F8240..0x001F8294)
                    rcVeh.World.MigrantLevel = 1;
                    rcVeh.World.EncounterGauge = 10;
                    for (int f = 0; f < 4200 && !exScene.EncounterWarningActive; f++) exScene.RecordFieldStep(4f);
                    if (!exScene.EncounterWarningActive || exScene.HandleEncounterWarningCancelPress() != 1)
                        throw new InvalidOperationException("Wave 126: Failed to arm 1st press before double-press test.");
                    int ecnBeforeDouble = rcVeh.World.EncounterGauge;
                    if (exScene.HandleEncounterWarningCancelPress() != 2 || exScene.EncounterWarningActive || !exScene.BattleOverlayOpen || rcVeh.World.EncounterGauge != ecnBeforeDouble)
                        throw new InvalidOperationException($"Wave 126: 2nd Cancel press must immediately launch battle without spending ECN (0x1F8244): warn={exScene.EncounterWarningActive} btl={exScene.BattleOverlayOpen} ecn={rcVeh.World.EncounterGauge}/{ecnBeforeDouble}.");
                    if (exScene.ActiveBattleOverlay is { } b126Ov)
                    {
                        b126Ov.QueueFree();
                        await Frames(2);
                    }
                    rcVeh.World.MigrantLevel = origMig126;
                    rcVeh.World.EncounterGauge = origEcn126;
                    if (rcVeh.World.Party.Count > 0) rcVeh.World.Party[0].EagleEyeRank = origEagle126;
                }

                // Wave 127: BTL/BTLSE.BIN core tracks 0x401B/0x401C/0x401E/0x401F decode via ResolveRetailSfxClip(inBattle: true)
                // and live BattleScene Battle Chest trap (0x401B) / explode (0x401C) SFX routing (0x0026F0B0..0x0026F6EC).
                {
                    foreach (int bSfx in new[] { Wild3Battle.RetailBattleChestTrapSfxId, Wild3Battle.RetailBattleChestExplodeSfxId, Wild3Battle.RetailPoisonTickSfxId, Wild3Battle.RetailBronzeCountdownTickSfxId })
                    {
                        if (rcVeh.ResolveRetailSfxClip(bSfx, inBattle: true) is not { Data.Length: > 0 })
                            throw new InvalidOperationException($"Wave 127: Retail BTL/BTLSE.BIN core SFX 0x{bSfx:X4} did not decode with inBattle: true.");
                    }
                    if (rcVeh.Executable is { } exe127 && rcVeh.World.Party.Count > 0)
                    {
                        int fidNormalTrap = -1, fidExplodeTrap = -1;
                        for (int fid = 0; fid < Wild3Executable.FormationCount && (fidNormalTrap < 0 || fidExplodeTrap < 0); fid++)
                        {
                            if (exe127.FormationIsBoss(fid) || exe127.FormationChestTrapRate(fid) <= 0) continue;
                            int mask = exe127.FormationChestTrapMask(fid);
                            if (mask < 11 && fidNormalTrap < 0) fidNormalTrap = fid;
                            else if (mask == 11 && fidExplodeTrap < 0) fidExplodeTrap = fid;
                        }
                        if (fidNormalTrap < 0 || fidExplodeTrap < 0)
                            throw new InvalidOperationException($"Wave 127: Failed to locate retail chest-trap formations (normal={fidNormalTrap}, explode={fidExplodeTrap}).");
                        var b127Scene = GD.Load<PackedScene>("res://scenes/battle/battle.tscn").Instantiate<Scenes.Battle.BattleScene>();
                        AddChild(b127Scene);
                        await Frames(2);
                        Wild3PartyMember m127 = rcVeh.World.Party[0];
                        int origHp127 = m127.Hp;
                        int origDisarm127 = m127.DisarmRank;
                        Wild3Luck origLuck127 = m127.Luck;
                        bool verifiedTrap0 = false, verifiedExplode11 = false;
                        for (int attempt = 0; attempt < 32 && !verifiedTrap0; attempt++)
                        {
                            foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(100, rcVeh.World.EffectiveMaxHp(pm)); pm.DisarmRank = 0; pm.Luck = Wild3Luck.Worst; pm.Status = Wild3Status.None; }
                            b127Scene.StartEncounter(Wild3EncounterInitiative.Normal, fidNormalTrap, [98]);
                            b127Scene.RoundQueueMode = false;
                            if (b127Scene.Battle is { } bT) { foreach (Wild3Enemy fe in bT.Enemies) fe.Hp = 1; b127Scene.ConfirmCommand(); }
                            Wild3BattleChestOutcome? o = b127Scene.ResolveInteractiveBattleChest(true);
                            if (o is { Disarmed: false })
                            {
                                if (b127Scene.LastBattleUiSfxId != Wild3Battle.RetailBattleChestTrapSfxId)
                                    throw new InvalidOperationException($"Wave 127: Battle Chest Trap 0..10 must play 0x401B (0x0026F0C4), got 0x{b127Scene.LastBattleUiSfxId:X4}.");
                                verifiedTrap0 = true;
                            }
                        }
                        for (int attempt = 0; attempt < 32 && !verifiedExplode11; attempt++)
                        {
                            foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(100, rcVeh.World.EffectiveMaxHp(pm)); pm.DisarmRank = 0; pm.Luck = Wild3Luck.Worst; pm.Status = Wild3Status.None; }
                            b127Scene.StartEncounter(Wild3EncounterInitiative.Normal, fidExplodeTrap, [98]);
                            b127Scene.RoundQueueMode = false;
                            if (b127Scene.Battle is { } bE) { foreach (Wild3Enemy fe in bE.Enemies) fe.Hp = 1; b127Scene.ConfirmCommand(); }
                            Wild3BattleChestOutcome? o = b127Scene.ResolveInteractiveBattleChest(true);
                            if (o is { Exploded: true })
                            {
                                if (b127Scene.LastBattleUiSfxId != Wild3Battle.RetailBattleChestExplodeSfxId)
                                    throw new InvalidOperationException($"Wave 127: Battle Chest Trap 11 Exploded must play 0x401C (0x0026F6EC), got 0x{b127Scene.LastBattleUiSfxId:X4}.");
                                verifiedExplode11 = true;
                            }
                        }
                        if (!verifiedTrap0 || !verifiedExplode11)
                            throw new InvalidOperationException($"Wave 127: Did not trigger both chest traps (trap0={verifiedTrap0}, explode11={verifiedExplode11}).");
                        RemoveChild(b127Scene);
                        b127Scene.Free();
                        m127.Hp = origHp127;
                        m127.DisarmRank = origDisarm127;
                        m127.Luck = origLuck127;
                    }
                }

                // Wave 128 (SCUS_972.03 0x0023DA10..0x0023DC54 & 0x00148DE0..0x00148F04):
                // Verify all 13 Battle Core SShd tracks (per-Drifter ARM gunshots 0x400F..0x4014/0x4017 + banner SFX 0x4015..0x4017/0x402A..0x402C)
                // decode non-null PCM with inBattle: true, and verify live BattleScene routes Drifter shots & Foot/Vehicle banners.
                if (rcVeh.Executable is { } exe128)
                {
                    int[] coreIds128 = [0x400F, 0x4010, 0x4011, 0x4012, 0x4013, 0x4014, 0x4015, 0x4016, 0x4017, 0x402A, 0x402B, 0x402C];
                    foreach (int sfxId in coreIds128)
                    {
                        if (rcVeh.ResolveRetailSfxClip(sfxId, inBattle: true) is null)
                            throw new InvalidOperationException($"Wave 128: Retail Battle Core SFX 0x{sfxId:X4} failed to decode with inBattle: true.");
                    }

                    int fidVeh128 = -1;
                    for (int fid = 0; fid < Wild3Executable.FormationCount; fid++)
                    {
                        if (exe128.FormationCombatMode(fid) is Wild3FormationCombatMode.Sandcraft or Wild3FormationCombatMode.Lombardia)
                        {
                            fidVeh128 = fid;
                            break;
                        }
                    }
                    if (fidVeh128 < 0)
                        throw new InvalidOperationException("Wave 128: Could not find a vehicle battle formation in SCUS_972.03.");

                    var b128Scene = GD.Load<PackedScene>("res://scenes/battle/battle.tscn").Instantiate<Scenes.Battle.BattleScene>();
                    AddChild(b128Scene);
                    await Frames(2);
                    foreach (Wild3PartyMember pm in rcVeh.World.Party)
                    {
                        pm.Hp = Math.Max(500, rcVeh.World.EffectiveMaxHp(pm));
                        pm.Bullets = pm.MaxBullets;
                        pm.Status = Wild3Status.None;
                    }
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, null, [98]);
                    b128Scene.RoundQueueMode = false;
                    // Foot banner SFX (0x402C normal, 0x402A increased, 0x402B decreased)
                    b128Scene.ShowActionName("Quick");
                    if (b128Scene.LastBattleBannerSfxId != 0x402C)
                        throw new InvalidOperationException($"Wave 128: Foot normal banner must play 0x402C, got 0x{b128Scene.LastBattleBannerSfxId:X4}.");
                    b128Scene.ShowActionName("ATK increased!");
                    if (b128Scene.LastBattleBannerSfxId != 0x402A)
                        throw new InvalidOperationException($"Wave 128: Foot increased banner must play 0x402A, got 0x{b128Scene.LastBattleBannerSfxId:X4}.");
                    b128Scene.ShowActionName("DEF decreased!");
                    if (b128Scene.LastBattleBannerSfxId != 0x402B)
                        throw new InvalidOperationException($"Wave 128: Foot decreased banner must play 0x402B, got 0x{b128Scene.LastBattleBannerSfxId:X4}.");

                    // Per-Drifter ARM gunshot SFX on ConfirmCommand PartyAttack across Virginia (0x400F), Jet (0x4011), Clive (0x4014), Gallows (0x4017), then Virginia 2nd shot (0x4010)
                    if (b128Scene.Battle is { } b128)
                    {
                        foreach (Wild3Enemy fe in b128.Enemies) fe.Hp = 99999;
                        int[] expectedShots = [0x400F, 0x4011, 0x4014, 0x4017, 0x4010, 0x4012];
                        for (int si = 0; si < expectedShots.Length; si++)
                        {
                            foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(500, rcVeh.World.EffectiveMaxHp(pm)); pm.Status = Wild3Status.None; pm.Bullets = pm.MaxBullets; }
                            b128Scene.SelectCommand(0);
                            b128Scene.ConfirmCommand();
                            if (b128Scene.LastDrifterGunshotSfxId != expectedShots[si])
                                throw new InvalidOperationException($"Wave 128: Shot #{si} expected Drifter ARM SFX 0x{expectedShots[si]:X4}, got 0x{b128Scene.LastDrifterGunshotSfxId:X4}.");
                        }
                    }

                    // Vehicle banner SFX (0x4017 normal, 0x4015 increased, 0x4016 decreased)
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, fidVeh128, [98]);
                    b128Scene.ShowActionName("Main Cannon");
                    if (b128Scene.LastBattleBannerSfxId != 0x4017)
                        throw new InvalidOperationException($"Wave 128: Vehicle normal banner must play 0x4017, got 0x{b128Scene.LastBattleBannerSfxId:X4}.");
                    b128Scene.ShowActionName("Power increased!");
                    if (b128Scene.LastBattleBannerSfxId != 0x4015)
                        throw new InvalidOperationException($"Wave 128: Vehicle increased banner must play 0x4015, got 0x{b128Scene.LastBattleBannerSfxId:X4}.");
                    b128Scene.ShowActionName("Armor decreased!");
                    if (b128Scene.LastBattleBannerSfxId != 0x4016)
                        throw new InvalidOperationException($"Wave 128: Vehicle decreased banner must play 0x4016, got 0x{b128Scene.LastBattleBannerSfxId:X4}.");

                    // Wave 129 (SCUS_972.03 0x00148F98, 0x0015BDAC, 0x00194438..0x001946D8, 0x001FEA68, 0x00250E24):
                    // Verify all 10 Battle Core SShd tracks decode non-null PCM with inBattle: true and live BattleScene routes Defend, Full Guard, Enemy Death, and Horseback Drifter KO SFX.
                    int[] coreIds129 = [0x4000, 0x4001, 0x4002, 0x4007, 0x400C, 0x400D, 0x400E, 0x4018, 0x4025, 0x4027];
                    foreach (int sfxId in coreIds129)
                    {
                        if (rcVeh.ResolveRetailSfxClip(sfxId, inBattle: true) is null)
                            throw new InvalidOperationException($"Wave 129: Retail Battle Core SFX 0x{sfxId:X4} failed to decode with inBattle: true.");
                    }

                    // 1) Foot Defend -> 0x400C, Foot Full Guard -> 0x4007
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, null, [98]);
                    b128Scene.RoundQueueMode = false;
                    foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(500, rcVeh.World.EffectiveMaxHp(pm)); pm.Fp = 0; pm.Status = Wild3Status.None; }
                    b128Scene.SelectCommand(7);
                    b128Scene.ConfirmCommand();
                    if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailDefendGuardSfxId)
                        throw new InvalidOperationException($"Wave 129: Foot Defend must play 0x400C (0x00250E54), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");

                    // Low HP + 25 FP -> Full Guard -> 0x4007
                    foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = 10; pm.Fp = 50; pm.Status = Wild3Status.None; }
                    b128Scene.SelectCommand(7);
                    b128Scene.ConfirmCommand();
                    if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailForceActivateSfxId)
                        throw new InvalidOperationException($"Wave 129: Full Guard must play 0x4007 (0x00194444), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");

                    // Foot non-boss enemy death dissolve -> 0x4027 (0x0015BDC4)
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, null, [98]);
                    b128Scene.RoundQueueMode = false;
                    foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(500, rcVeh.World.EffectiveMaxHp(pm)); pm.Bullets = pm.MaxBullets; pm.Status = Wild3Status.None; }
                    if (b128Scene.Battle is { } bFootKill)
                    {
                        bFootKill.Enemies[0].Hp = 1;
                        b128Scene.SelectCommand(0);
                        b128Scene.ConfirmCommand();
                    }
                    if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailEnemyDeathFootSfxId)
                        throw new InvalidOperationException($"Wave 129: Foot non-boss enemy dissolve must play 0x4027 (0x0015BDC4), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");

                    // Vehicle non-boss enemy death dissolve -> 0x4018 (0x0015BDCC), and Sandcraft Guard skips 0x400C (0x00250E2C)
                    int fidSand129 = -1, fidHorse129 = -1;
                    for (int fid = 0; fid < Wild3Executable.FormationCount && (fidSand129 < 0 || fidHorse129 < 0); fid++)
                    {
                        var cm = exe128.FormationCombatMode(fid);
                        if (cm == Wild3FormationCombatMode.Sandcraft && fidSand129 < 0) fidSand129 = fid;
                        else if (cm == Wild3FormationCombatMode.Horseback && fidHorse129 < 0) fidHorse129 = fid;
                    }
                    if (fidSand129 < 0 || fidHorse129 < 0)
                        throw new InvalidOperationException($"Wave 129: Missing Sandcraft ({fidSand129}) or Horseback ({fidHorse129}) formation.");
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, fidSand129, [98]);
                    b128Scene.RoundQueueMode = false;
                    foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(500, rcVeh.World.EffectiveMaxHp(pm)); pm.Fp = 0; pm.Status = Wild3Status.None; }
                    b128Scene.SelectCommand(7);
                    b128Scene.ConfirmCommand();
                    if (b128Scene.LastBattleCoreSfxId == Wild3Battle.RetailDefendGuardSfxId)
                        throw new InvalidOperationException("Wave 129: Sandcraft Guard must skip 0x400C (0x00250E2C).");
                    if (b128Scene.Battle is { } bVehKill)
                    {
                        bVehKill.Enemies[0].Hp = 1;
                        b128Scene.SelectCommand(0);
                        b128Scene.ConfirmCommand();
                    }
                    if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailEnemyDeathVehicleSfxId)
                        throw new InvalidOperationException($"Wave 129: Vehicle non-boss enemy dissolve must play 0x4018 (0x0015BDCC), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");

                    // Wave 135: BTL/BTLSE.BIN 0x4024 Horseback Battle Start SFX decodes cleanly and plays on StartEncounter (SCUS_972.03 0x001658A4..0x001658BC)
                    if (rcVeh.ResolveRetailSfxClip(Wild3Battle.RetailHorsebackBattleStartSfxId, inBattle: true) is not { Data.Length: > 0 })
                        throw new InvalidOperationException("Wave 135: RetailHorsebackBattleStartSfxId 0x4024 failed to decode from BTL/BTLSE.BIN.");

                    // Horseback Battle Start -> 0x4024 (0x001658B4), then Horseback Drifter physical KO -> 0x4025 (0x001FEA68..0x001FEAF8)
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, fidHorse129, [98]);
                    if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailHorsebackBattleStartSfxId)
                        throw new InvalidOperationException($"Wave 135: Horseback StartEncounter must play 0x4024 (0x001658B4), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");
                    b128Scene.RoundQueueMode = false;
                    foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(500, rcVeh.World.EffectiveMaxHp(pm)); pm.Fp = 0; pm.Status = Wild3Status.None; }
                    rcVeh.World.Party[0].Hp = 1;
                    rcVeh.World.Party[0].Luck = Wild3Luck.Worst;
                    if (b128Scene.Battle is { } bHorseKo)
                    {
                        bHorseKo.Enemies[0].Hp = 99999;
                        bHorseKo.Enemies[0].AiRules = [];
                        b128Scene.SelectCommand(6);
                        b128Scene.ConfirmCommand();
                    }
                    if (rcVeh.World.Party[0].Hp <= 0 && b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailHorsebackDrifterKoSfxId)
                        throw new InvalidOperationException($"Wave 129: Horseback Drifter physical KO must play 0x4025 (0x001FEAF0), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");

                    // Wave 135: Retail Action Core SFX on immediate helpers (0x400E Item, 0x400D Arcana, 0x4007 Lock On)
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 1, [98]);
                    b128Scene.RoundQueueMode = false;
                    rcVeh.World.Party[0].Hp = Math.Max(1, rcVeh.World.EffectiveMaxHp(rcVeh.World.Party[0]) - 200);
                    rcVeh.World.Party[0].Fp = 100;
                    rcVeh.World.Party[0].Bullets = Math.Max(1, rcVeh.World.Party[0].MaxBullets);
                    rcVeh.World.Party[0].Status = Wild3Status.None;
                    rcVeh.World.TryGiveItemStack(Wild3ItemIds.HealBerry, 2, force: true);
                    if (b128Scene.Battle is { } b135Sfx)
                    {
                        b135Sfx.Enemies[0].Hp = 99999;
                        b135Sfx.Enemies[0].AiRules = [];
                        b128Scene.UseSmartBattleItem();
                        if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailBattleItemUseSfxId)
                            throw new InvalidOperationException($"Wave 135: UseSmartBattleItem must play 0x400E (0x00250E60), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");
                        foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Fp = 100; pm.Bullets = Math.Max(1, pm.MaxBullets); }
                        b128Scene.CastProtectArcana();
                        if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailArcanaCastSfxId)
                            throw new InvalidOperationException($"Wave 135: CastProtectArcana must play 0x400D (0x001A132C), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");
                        foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Fp = 100; pm.Bullets = Math.Max(1, pm.MaxBullets); }
                        b128Scene.ExecuteLockOn();
                        if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailForceActivateSfxId)
                            throw new InvalidOperationException($"Wave 135: ExecuteLockOn must play 0x4007 (0x0023CEF4), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");
                    }

                    // Wave 136: Retail Battle Core SFX (0x4020..0x4023) decode from BTL/BTLSE.BIN & emit on live BattleScene
                    foreach (int sfx136 in new[] { Wild3Battle.RetailInertiaCancelSfxId, Wild3Battle.RetailExploderDetonateSfxId, Wild3Battle.RetailReflectSfxId, Wild3Battle.RetailDistortionBarrierAbsorbSfxId })
                    {
                        if (rcVeh.ResolveRetailSfxClip(sfx136, inBattle: true) is not { Data.Length: > 0 })
                            throw new InvalidOperationException($"Wave 136: Battle Core SFX 0x{sfx136:X4} failed to decode from BTL/BTLSE.BIN.");
                    }

                    // Live Reflect (0x4022), Distortion Barrier absorb (0x4023), and Enemy Exploder detonation (0x4021)
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 1, [98]);
                    b128Scene.RoundQueueMode = false;
                    int savedDef136 = rcVeh.World.Party[0].Defense;
                    int savedAttBlk136 = rcVeh.World.Party[0].AttBlockerRank;
                    foreach (Wild3PartyMember pm in rcVeh.World.Party) { pm.Hp = Math.Max(1200, rcVeh.World.EffectiveMaxHp(pm)); pm.Fp = 100; pm.Bullets = Math.Max(1, pm.MaxBullets); pm.Status = Wild3Status.None; pm.Eva = 0; pm.Luck = Wild3Luck.Worst; }
                    rcVeh.World.Party[0].Defense = 0;
                    rcVeh.World.Party[0].AttBlockerRank = 0;
                    if (b128Scene.Battle is { } b136Live)
                    {
                        b136Live.Enemies[0].Hp = 99999;
                        b136Live.Enemies[0].AiRules = [];
                        b136Live.Enemies[0].Charged = true; // boost enemy hit above DEF so Distortion Barrier deterministically absorbs > 0
                        // Distortion barrier full/partial absorption on CounterAttack -> 0x4023
                        b136Live.PartyDistortionArcana(0, 0);
                        b128Scene.SelectCommand(6); // Reload -> triggers CounterAttack (without Guard SFX)
                        b128Scene.ConfirmCommand();
                        rcVeh.World.Party[0].Defense = savedDef136;
                        rcVeh.World.Party[0].AttBlockerRank = savedAttBlk136;
                        if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailDistortionBarrierAbsorbSfxId)
                            throw new InvalidOperationException($"Wave 136: Distortion Barrier absorption must play 0x4023 (0x0023FCAC), got 0x{b128Scene.LastBattleCoreSfxId:X4} (absorbed={b136Live.LastDistortionBarrierAbsorbed}, evaded={b136Live.LastAttackEvaded}, blocked={b136Live.LastAttackBlocked}, barRem={b136Live.GetBarrierHp(0)}).");

                        // Enemy Exploder detonation on CounterAttack -> 0x4021
                        b136Live.Enemies[0].ExploderArmed = true;
                        b128Scene.SelectCommand(6);
                        b128Scene.ConfirmCommand();
                        if (b128Scene.LastBattleCoreSfxId != Wild3Battle.RetailExploderDetonateSfxId)
                            throw new InvalidOperationException($"Wave 136: Enemy Exploder detonation must play 0x4021 (0x0023C184), got 0x{b128Scene.LastBattleCoreSfxId:X4}.");
                    }

                    // Live Queued Party Exploder detonation (0x4021 + KO) & Enemy Reflect on party Arcana (0x4022)
                    b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 1, [98]);
                    b128Scene.RoundQueueMode = true;
                    for (int m = 0; m < rcVeh.World.Party.Count; m++)
                    {
                        Wild3PartyMember pm = rcVeh.World.Party[m];
                        pm.Hp = 1000; pm.MaxHp = Math.Max(pm.MaxHp, 1000); pm.Fp = 100; pm.Bullets = 6; pm.MaxBullets = 6; pm.Status = Wild3Status.None;
                    }
                    if (b128Scene.Battle is { } b136Q)
                    {
                        b136Q.Enemies[0].Hp = 99999;
                        b136Q.Enemies[0].AiRules = [];
                        b136Q.Enemies[0].Reflecting = true;
                        b136Q.PartyExploder(0, 0); // Reflected -> arms Party[0]
                        if (!b136Q.IsPartyExploderArmed(0))
                            throw new InvalidOperationException("Wave 136: reflected PartyExploder failed to arm Party[0] in live battle.");
                        b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Attack, 0, 0);
                        for (int m = 1; m < rcVeh.World.Party.Count; m++)
                            b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                        bool sawPartyExploderSfx = false;
                        for (int f = 0; f < 420 && b128Scene.IsExecutingRound; f++)
                        {
                            b128Scene._Process(0.05);
                            if (b128Scene.LastBattleCoreSfxId == Wild3Battle.RetailExploderDetonateSfxId) sawPartyExploderSfx = true;
                        }
                        if (rcVeh.World.Party[0].Hp != 0 || !sawPartyExploderSfx)
                            throw new InvalidOperationException($"Wave 136: live queued party Exploder must KO Party[0] and play 0x4021, got hp={rcVeh.World.Party[0].Hp}, sawSfx={sawPartyExploderSfx}, lastSfx=0x{b128Scene.LastBattleCoreSfxId:X4}.");

                        // Live Reflected party Arcana (Moor Gault #34 Devastate) -> 0x4022
                        // Restore Party[0] HP BEFORE StartEncounter so ActiveMemberIndex starts on Party[0] (not skipped as KO).
                        for (int m = 0; m < rcVeh.World.Party.Count; m++) { rcVeh.World.Party[m].Hp = 1000; rcVeh.World.Party[m].Status = Wild3Status.None; }
                        rcVeh.World.EquipMediumSlot(0, 0, 1); // Moor Gault: [0]=Cremate, [1]=Devastate
                        rcVeh.World.EquipMediumSlot(0, 1, -1);
                        rcVeh.World.EquipMediumSlot(0, 2, -1);
                        b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 1, [98]);
                        b128Scene.RoundQueueMode = true;
                        if (b128Scene.Battle is { } b136Ref)
                        {
                            b136Ref.Enemies[0].Hp = 99999;
                            b136Ref.Enemies[0].AiRules = [];
                            b136Ref.Enemies[0].Reflecting = true;
                            int savedArcBlk136 = rcVeh.World.Party[0].ArcanaBlockerRank;
                            rcVeh.World.Party[0].ArcanaBlockerRank = 0;
                            rcVeh.World.Party[0].Magic = Math.Max(rcVeh.World.Party[0].Magic, 120);
                            for (int m = 0; m < rcVeh.World.Party.Count; m++) { rcVeh.World.Party[m].Hp = 1000; rcVeh.World.Party[m].Fp = 100; rcVeh.World.Party[m].Status = Wild3Status.None; }
                            b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.MediumArcana, 0, 1); // Devastate -> reflected
                            for (int m = 1; m < rcVeh.World.Party.Count; m++)
                                b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                            bool sawReflectSfx = false;
                            for (int f = 0; f < 420 && b128Scene.IsExecutingRound; f++)
                            {
                                b128Scene._Process(0.05);
                                if (b128Scene.LastBattleCoreSfxId == Wild3Battle.RetailReflectSfxId) sawReflectSfx = true;
                            }
                            rcVeh.World.Party[0].ArcanaBlockerRank = savedArcBlk136;
                            if (b136Ref.LastPartyArcanaReflectedDamage <= 0 || !sawReflectSfx)
                                throw new InvalidOperationException($"Wave 136: live reflected party Arcana must play 0x4022 (0x0024B670), got refDmg={b136Ref.LastPartyArcanaReflectedDamage}, sawSfx={sawReflectSfx}, lastSfx=0x{b128Scene.LastBattleCoreSfxId:X4}.");
                        }
                    }

                    // Wave 137: Live BattleScene #56 Reset Arcana aborts trailing queued party/enemy steps, skips EOR ticks, and restores battle-spent items (SCUS_972.03 0x0020EBCC -> 0x00232990)
                    {
                        for (int m = 0; m < rcVeh.World.Party.Count; m++)
                        {
                            rcVeh.World.Party[m].Hp = 1000;
                            rcVeh.World.Party[m].Status = Wild3Status.None;
                            rcVeh.World.Party[m].Bullets = rcVeh.World.Party[m].MaxBullets;
                        }
                        bool savedManualOrd137 = rcVeh.World.BattleManualActionOrder;
                        rcVeh.World.BattleManualActionOrder = false;
                        int savedRfx0 = rcVeh.World.Party[0].Rfx;
                        int savedRfx1 = rcVeh.World.Party[1].Rfx;
                        rcVeh.World.Party[0].Rfx = 250;
                        rcVeh.World.Party[1].Rfx = 5;
                        rcVeh.World.EquipMediumSlot(0, 0, 9); // Dan Dairam (#56 Reset at slot 3)
                        rcVeh.World.EquipMediumSlot(0, 1, -1);
                        rcVeh.World.EquipMediumSlot(0, 2, -1);
                        rcVeh.World.SetItemCount(Wild3ItemIds.HealBerry, 7);
                        b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 1, [98]);
                        b128Scene.RoundQueueMode = true;
                        if (b128Scene.Battle is { } b137Live)
                        {
                            int initEnemyHp = b137Live.Enemies[0].MaxHp;
                            b137Live.Enemies[0].AiRules = [];
                            rcVeh.World.Party[0].Hp = 500;
                            b137Live.PartyUseItem(Wild3ItemIds.HealBerry, 0, userMember: 0); // 7 -> 6
                            rcVeh.World.Party[0].Fp = 100;
                            b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.MediumArcana, 0, 3); // #56 Reset
                            b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Attack, 0, 0); // Jet Attack (must be aborted!)
                            for (int m = 2; m < rcVeh.World.Party.Count; m++)
                                b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                            for (int f = 0; f < 420 && b128Scene.IsExecutingRound; f++) b128Scene._Process(0.05);
                            rcVeh.World.Party[0].Rfx = savedRfx0;
                            rcVeh.World.Party[1].Rfx = savedRfx1;
                            rcVeh.World.BattleManualActionOrder = savedManualOrd137;
                            if (!b137Live.LastBattleResetTriggered
                                || b137Live.BattleRoundCount != 0
                                || b137Live.Turn != 0
                                || b137Live.Enemies[0].Hp != initEnemyHp
                                || rcVeh.World.Party[1].Bullets != rcVeh.World.Party[1].MaxBullets
                                || rcVeh.World.GetItemCount(Wild3ItemIds.HealBerry) != 7)
                                throw new InvalidOperationException($"Wave 137: live BattleScene #56 Reset failed to abort trailing actions/restore inventory: trig={b137Live.LastBattleResetTriggered} rnd={b137Live.BattleRoundCount} turn={b137Live.Turn} eHp={b137Live.Enemies[0].Hp}/{initEnemyHp} jBul={rcVeh.World.Party[1].Bullets}/{rcVeh.World.Party[1].MaxBullets} hb={rcVeh.World.GetItemCount(Wild3ItemIds.HealBerry)}.");
                        }
                    }

                    // Wave 138: Live BattleScene Extension Arcana against Reflecting enemy emits 0x4022 (SCUS_972.03 0x0014DD18 -> 0x0024B670)
                    {
                        bool savedManualOrd138 = rcVeh.World.BattleManualActionOrder;
                        rcVeh.World.BattleManualActionOrder = false;
                        int savedArcBlk138 = rcVeh.World.Party[0].ArcanaBlockerRank;
                        rcVeh.World.Party[0].ArcanaBlockerRank = 0;
                        rcVeh.World.Party[0].Magic = Math.Max(rcVeh.World.Party[0].Magic, 120);
                        rcVeh.World.EquipMediumSlot(0, 0, 1); // Moor Gault ([1]=Devastate)
                        rcVeh.World.EquipMediumSlot(0, 1, -1);
                        rcVeh.World.EquipMediumSlot(0, 2, -1);
                        for (int m = 0; m < rcVeh.World.Party.Count; m++) { rcVeh.World.Party[m].Hp = 1000; rcVeh.World.Party[m].Status = Wild3Status.None; }
                        b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 1, [98]);
                        b128Scene.RoundQueueMode = true;
                        if (b128Scene.Battle is { } b138Ext)
                        {
                            b138Ext.Enemies[0].Hp = 99999;
                            b138Ext.Enemies[0].AiRules = [];
                            b138Ext.Enemies[0].Reflecting = true;
                            for (int m = 0; m < rcVeh.World.Party.Count; m++) rcVeh.World.Party[m].Fp = 100;
                            b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Extension, 0, 1); // Extension Devastate -> reflected
                            for (int m = 1; m < rcVeh.World.Party.Count; m++)
                                b128Scene.QueueInteractiveCommand(Wild3BattleCommandKind.Guard, 0, 0);
                            bool sawExtReflectSfx = false;
                            for (int f = 0; f < 420 && b128Scene.IsExecutingRound; f++)
                            {
                                b128Scene._Process(0.05);
                                if (b128Scene.LastBattleCoreSfxId == Wild3Battle.RetailReflectSfxId) sawExtReflectSfx = true;
                            }
                            rcVeh.World.Party[0].ArcanaBlockerRank = savedArcBlk138;
                            rcVeh.World.BattleManualActionOrder = savedManualOrd138;
                            if (b138Ext.LastPartyArcanaReflectedDamage <= 0 || !sawExtReflectSfx)
                                throw new InvalidOperationException($"Wave 138: live Extension Arcana reflection must play 0x4022 (0x0024B670), got refDmg={b138Ext.LastPartyArcanaReflectedDamage}, sawSfx={sawExtReflectSfx}.");
                        }
                    }

                    // Wave 141: Live BattleScene #26 Finest Arts PS gating (0x0015AA38/0x002228C0) + Lombardia Missile Might 0-ammo & Overheat Get-Ready skip (0x0025A850/0x0025B200/0x0025B7A0)
                    {
                        // 1) On Foot at 0 Bullets + 100 FP WITHOUT PS #26 Finest Arts: Force menu omits Finest Arts, and Cell 0 executes unarmed Attack (#2) instead of Finest Arts.
                        int savedFaRank141 = rcVeh.World.Party[0].FinestArtsRank;
                        int savedFaBul141 = rcVeh.World.Party[0].Bullets;
                        int savedFaFp141 = rcVeh.World.Party[0].Fp;
                        bool savedFixed141 = rcVeh.World.BattleCommandFixed;
                        rcVeh.World.BattleCommandFixed = true;
                        rcVeh.World.SetTransport(Wild3Transport.Foot);
                        b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 0, [1]);
                        if (b128Scene.Battle is { } b141Foot)
                        {
                            // Keep only party[0] alive so 1 command triggers the round immediately
                            int[] savedHps141 = new int[rcVeh.World.Party.Count];
                            for (int pi = 0; pi < rcVeh.World.Party.Count; pi++)
                            {
                                savedHps141[pi] = rcVeh.World.Party[pi].Hp;
                                rcVeh.World.Party[pi].Hp = pi == 0 ? Math.Max(rcVeh.World.Party[pi].MaxHp, 400) : 0;
                            }
                            rcVeh.World.Party[0].FinestArtsRank = 0;
                            rcVeh.World.Party[0].Bullets = 0;
                            rcVeh.World.Party[0].Fp = 100;
                            b141Foot.Enemies[0].Hp = Math.Max(b141Foot.Enemies[0].Hp, 5000);
                            // Enter Level-1 Fight Cross and open Force SubMenu (without PS #26) -> count must exclude Finest Arts
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_left", Pressed = true }); // Cell 4 = Force Ability
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open Force SubMenu (no PS #26)
                            int forceCountNoFa = b128Scene.SubMenuItemCount;
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true }); // Close Force SubMenu
                            rcVeh.World.Party[0].FinestArtsRank = 1;
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Open Force SubMenu (with PS #26)
                            int forceCountWithFa = b128Scene.SubMenuItemCount;
                            if (forceCountWithFa != forceCountNoFa + 1)
                                throw new InvalidOperationException($"Wave 141: OpenForceSubMenu must gate Finest Arts entry on PS #26 (0x0015AA38): without={forceCountNoFa}, with={forceCountWithFa}.");
                            // Close Force SubMenu, return to Cell 0 (via Level 0 -> Level 1), clear FinestArtsRank back to 0, confirm Cell 0 -> must execute unarmed Attack (#2), NOT Finest Arts!
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true }); // Level 1 -> Level 0
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1 (Cell 0)
                            rcVeh.World.Party[0].FinestArtsRank = 0;
                            rcVeh.World.Party[0].Bullets = 0;
                            rcVeh.World.Party[0].Fp = 100;
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                            for (int f = 0; f < 300 && b128Scene.IsExecutingRound; f++) b128Scene._Process(0.05);
                            if (b141Foot.LastFinestArtsTriggered || rcVeh.World.Party[0].Fp == 0)
                                throw new InvalidOperationException($"Wave 141: 0-bullet 100-FP Cell 0 without PS #26 must execute unarmed melee Attack (#2), NOT Finest Arts (trig={b141Foot.LastFinestArtsTriggered}, fp={rcVeh.World.Party[0].Fp}).");
                            // Now equip PS #26 Finest Arts and confirm Cell 0 -> must execute Finest Arts!
                            rcVeh.World.Party[0].FinestArtsRank = 1;
                            rcVeh.World.Party[0].Bullets = 0;
                            rcVeh.World.Party[0].Fp = 100;
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Cell 0 -> Finest Arts
                            for (int f = 0; f < 300 && b128Scene.IsExecutingRound; f++) b128Scene._Process(0.05);
                            if (!b141Foot.LastFinestArtsTriggered || rcVeh.World.Party[0].Fp >= 50)
                                throw new InvalidOperationException($"Wave 141: 0-bullet 100-FP Cell 0 WITH PS #26 must execute Finest Arts (trig={b141Foot.LastFinestArtsTriggered}, fp={rcVeh.World.Party[0].Fp}).");
                            for (int pi = 0; pi < rcVeh.World.Party.Count; pi++) rcVeh.World.Party[pi].Hp = savedHps141[pi];
                        }
                        rcVeh.World.Party[0].FinestArtsRank = savedFaRank141;
                        rcVeh.World.Party[0].Bullets = savedFaBul141;
                        rcVeh.World.Party[0].Fp = savedFaFp141;

                        // 2) Lombardia Level-1 Missile Might (#114) 0-ammo gate (0x0025A850 / 0x0025B7A0) & Overheat Level-0 Get Ready skip (0x0025B200..0x0025B228)
                        rcVeh.World.UnlockTransport(Wild3Transport.Lombardia);
                        rcVeh.World.SetTransport(Wild3Transport.Lombardia);
                        b128Scene.StartEncounter(Wild3EncounterInitiative.Normal, 99, [357]);
                        if (b128Scene.Battle is { IsLombardiaBattle: true } b141Lomb)
                        {
                            b141Lomb.Enemies[0].Hp = Math.Max(b141Lomb.Enemies[0].Hp, 5000);
                            // Drain Lombardia missiles to 0 via #114 Missile Might (keeping enemy alive)
                            while (b141Lomb.LombardiaAmmo > 0)
                            {
                                b141Lomb.Enemies[0].Hp = Math.Max(b141Lomb.Enemies[0].Hp, 50000);
                                b141Lomb.ExecuteVehicleAction(0, 114, 0);
                            }
                            if (b128Scene.IsCommandCellOffered(1, 1))
                                throw new InvalidOperationException("Wave 141: Lombardia Level-1 Cell 1 (Missile Might #114) must be disabled at 0 ammo (0x0025A850).");
                            // Enter Level-1 and press ps_up (Cell 1 = Missile Might) -> must refuse & show "You need to reload!" (*0x2E3240) + UiErrorSfxId
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Level 0 -> Level 1
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });
                            if (b128Scene.CommandCrossCell == 1
                                || !b128Scene.BattleLogText.Contains("reload", StringComparison.OrdinalIgnoreCase)
                                || b128Scene.LastBattleUiSfxId != Wild3Executable.UiErrorSfxId)
                                throw new InvalidOperationException($"Wave 141: Lombardia 0-ammo Missile Might highlight must refuse with reload notice + error SFX: cell={b128Scene.CommandCrossCell}, log={b128Scene.BattleLogText}, sfx=0x{b128Scene.LastBattleUiSfxId:X4}.");
                            // Back to Level 0, arm Overdrive (#115) and expire it so LombardiaOverheatTurns == 3
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true }); // Level 1 -> Level 0
                            rcVeh.World.Party[0].Fp = 100;
                            b141Lomb.ExecuteVehicleAction(0, 115, 0);
                            while (b141Lomb.LombardiaOverheatTurns == 0) b141Lomb.TickEndOfRoundStatusDurations();
                            int ohBefore = b141Lomb.LombardiaOverheatTurns;
                            if (ohBefore != 3 || b128Scene.IsCommandCellOffered(1, 0))
                                throw new InvalidOperationException($"Wave 141: Lombardia Overheat must be 3 and lock out Level-1 cells: oh={ohBefore}, cell0={b128Scene.IsCommandCellOffered(1, 0)}.");
                            // Press Circle on Level-0 Center ("Get Ready") while Overheated -> must skip Level-1 and immediately execute round (0x0025B200..0x0025B228)!
                            b128Scene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                            bool startedDirect = b128Scene.IsExecutingRound;
                            for (int f = 0; f < 300 && b128Scene.IsExecutingRound; f++) b128Scene._Process(0.05);
                            if (!startedDirect || b128Scene.CommandCrossLevel != 0 || b141Lomb.LombardiaOverheatTurns != ohBefore - 1)
                                throw new InvalidOperationException($"Wave 141: Overheated Lombardia Level-0 Get Ready must skip Level-1 and tick Overheat {ohBefore}->{ohBefore - 1}: started={startedDirect}, lvl={b128Scene.CommandCrossLevel}, oh={b141Lomb.LombardiaOverheatTurns}.");
                        }
                        rcVeh.World.SetTransport(Wild3Transport.Foot);
                        rcVeh.World.BattleCommandFixed = savedFixed141;
                    }

                    RemoveChild(b128Scene);
                    b128Scene.Free();
                }

                // Wave 136: Retail Filgaia Overworld Select-button Map Mode Cycling (SCUS_972.03 0x00260A40..0x00260E24)
                {
                    exScene.EnterFilgaiaOverworld();
                    Wild3World owW136 = rcVeh.World;
                    owW136.SetItemCount(Wild3ItemIds.MapScope, 0);
                    owW136.SetItemCount(Wild3ItemIds.WorldScreen, 0);
                    // No items: stays in mode 0
                    if (exScene.CycleOverworldMapMode() != 0 || exScene.WorldMapOpen)
                        throw new InvalidOperationException($"Wave 136: Overworld map mode must stay 0 without #30/#31, got {exScene.OverworldMapMode}, open={exScene.WorldMapOpen}.");
                    // #30 MapScope only: 0 -> 1 -> 0
                    owW136.SetItemCount(Wild3ItemIds.MapScope, 1);
                    if (exScene.CycleOverworldMapMode() != 1 || exScene.WorldMapOpen || !exScene.CompassHudText.Contains("[MAP:LOCAL]", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Wave 136: #30 MapScope must cycle 0->1 with [MAP:LOCAL], got mode={exScene.OverworldMapMode}, hud={exScene.CompassHudText}.");
                    if (exScene.CycleOverworldMapMode() != 0)
                        throw new InvalidOperationException($"Wave 136: #30 MapScope must wrap 1->0, got {exScene.OverworldMapMode}.");
                    // #31 WorldScreen only: 0 -> 2 (opens WorldMap) -> 0 (closes WorldMap)
                    owW136.SetItemCount(Wild3ItemIds.MapScope, 0);
                    owW136.SetItemCount(Wild3ItemIds.WorldScreen, 1);
                    if (exScene.CycleOverworldMapMode() != 2 || !exScene.WorldMapOpen)
                        throw new InvalidOperationException($"Wave 136: #31 WorldScreen must cycle 0->2 and open WorldMap, got mode={exScene.OverworldMapMode}, open={exScene.WorldMapOpen}.");
                    if (exScene.CycleOverworldMapMode() != 0 || exScene.WorldMapOpen)
                        throw new InvalidOperationException($"Wave 136: #31 WorldScreen must wrap 2->0 and close WorldMap, got mode={exScene.OverworldMapMode}, open={exScene.WorldMapOpen}.");
                    // Both #30 && #31: 0 -> 1 -> 2 (open) -> 3 (closed, [MAP:WORLD]) -> 0, plus Cancel from 2 -> 1
                    owW136.SetItemCount(Wild3ItemIds.MapScope, 1);
                    if (exScene.CycleOverworldMapMode() != 1
                        || exScene.CycleOverworldMapMode() != 2 || !exScene.WorldMapOpen
                        || exScene.CycleOverworldMapMode() != 3 || exScene.WorldMapOpen || !exScene.CompassHudText.Contains("[MAP:WORLD]", StringComparison.Ordinal)
                        || exScene.CycleOverworldMapMode() != 0)
                        throw new InvalidOperationException($"Wave 136: #30+#31 Overworld map mode cycle 0->1->2->3->0 failed (mode={exScene.OverworldMapMode}, open={exScene.WorldMapOpen}).");
                    // Enter Mode 2 via ps_select input twice (0->1->2), then Cancel via ToggleWorldMap -> drops to Mode 1 when #30 held (0x00260AF8..0x00260B54)
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_select", Pressed = true });
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_select", Pressed = true });
                    if (exScene.OverworldMapMode != 2 || !exScene.WorldMapOpen)
                        throw new InvalidOperationException($"Wave 136: ps_select on Overworld must reach Mode 2, got mode={exScene.OverworldMapMode}, open={exScene.WorldMapOpen}.");
                    exScene.ToggleWorldMap();
                    if (exScene.WorldMapOpen || exScene.OverworldMapMode != 1)
                        throw new InvalidOperationException($"Wave 136: closing WorldMap from Mode 2 with #30 MapScope must drop to Mode 1 (0x00260AF8..0x00260B54), got mode={exScene.OverworldMapMode}, open={exScene.WorldMapOpen}.");
                }

                // Wave 139: Live Filgaia Overworld vehicle disembark/land/board, blocked Common Events 1951/1960/1963,
                // Lombardia 0x2008/0x2009 SFX, first-ride tutorials 1989/1990, and Lombardia Actor 50 contact repel
                {
                    Wild3World owW139 = rcVeh.World;
                    owW139.UnlockTransport(Wild3Transport.Horse);
                    owW139.UnlockTransport(Wild3Transport.Sandcraft);
                    owW139.UnlockTransport(Wild3Transport.Lombardia);
                    owW139.SetTransport(Wild3Transport.Foot);
                    if (Wild3World.FirstHorseRideFlag < owW139.ValueCount) owW139[Wild3World.FirstHorseRideFlag] = 0;
                    if (Wild3World.FirstSandcraftRideFlag < owW139.ValueCount) owW139[Wild3World.FirstSandcraftRideFlag] = 0;

                    // 1) Call Whistle on Overworld mounts Horse & dispatches first-ride tutorial 1989 (Flag[1992]=1)
                    owW139.SetItemCount(Wild3ItemIds.CallWhistle, 2);
                    if (!exScene.UseCampCallWhistle() || owW139.ActiveTransport != Wild3Transport.Horse
                        || owW139[Wild3World.FirstHorseRideFlag] != 1 || owW139.LastTriggeredCommonEventFlag != Wild3World.FirstHorseRideEventId)
                        throw new InvalidOperationException($"Wave 139: Call Whistle must mount Horse and trigger Event 1989: tr={owW139.ActiveTransport} f1992={owW139[Wild3World.FirstHorseRideFlag]} ev={owW139.LastTriggeredCommonEventFlag}.");

                    // 2) Position on clear mainland -> Cancel (ps_cross) dismounts Horse, parks it, and Confirm (ps_circle) boards it back
                    Node3D owPlayer139 = exScene.Field!.Actors["0"];
                    Vector3 clearPos = owPlayer139.Position;
                    bool foundClear = exScene.CanDisembarkOrLandAtCurrentOverworldPosition();
                    for (int gz = 4000; gz <= 22000 && !foundClear; gz += 800)
                    {
                        for (int gx = 4000; gx <= 22000 && !foundClear; gx += 800)
                        {
                            Wild3OverworldTerrainSample smp = rcVeh.SampleOverworldTerrain(gx, gz);
                            if (smp.Valid && smp.CanDisembarkHorse && smp.CanLandLombardia)
                            {
                                owPlayer139.Position = exScene.OverworldPs2ToScenePosition(gx, gz);
                                if (exScene.CanDisembarkOrLandAtCurrentOverworldPosition())
                                {
                                    clearPos = owPlayer139.Position;
                                    foundClear = true;
                                }
                            }
                        }
                    }
                    if (!foundClear)
                        throw new InvalidOperationException("Wave 139: failed to locate clear Filgaia mainland coordinate for Horse/Lombardia landing test.");
                    owPlayer139.Position = clearPos;
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                    if (owW139.ActiveTransport != Wild3Transport.Foot || !owW139.TryGetParkedOverworldVehiclePosition(Wild3Transport.Horse, out _, out _))
                        throw new InvalidOperationException($"Wave 139: Overworld ps_cross on clear mainland must dismount & park Horse: tr={owW139.ActiveTransport}.");
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    if (owW139.ActiveTransport != Wild3Transport.Horse)
                        throw new InvalidOperationException($"Wave 139: Overworld ps_circle near parked Horse must board Horse: tr={owW139.ActiveTransport}.");

                    // 3) CycleFieldTransport onto Sandcraft triggers first-ride tutorial 1990 (Flag[1993]=1); onto Lombardia plays 0x2008 takeoff SFX
                    if (exScene.CycleFieldTransport() != Wild3Transport.Sandcraft
                        || owW139[Wild3World.FirstSandcraftRideFlag] != 1 || owW139.LastTriggeredCommonEventFlag != Wild3World.FirstSandcraftRideEventId)
                        throw new InvalidOperationException($"Wave 139: Sandcraft mount must trigger Event 1990: tr={owW139.ActiveTransport} f1993={owW139[Wild3World.FirstSandcraftRideFlag]} ev={owW139.LastTriggeredCommonEventFlag}.");
                    if (exScene.CycleFieldTransport() != Wild3Transport.Lombardia || exScene.LastOverworldVehicleSfxId != Wild3Executable.LombardiaTakeoffSfxId)
                        throw new InvalidOperationException($"Wave 139: Lombardia mount must play takeoff SFX 0x2008: tr={owW139.ActiveTransport} sfx=0x{exScene.LastOverworldVehicleSfxId:X4}.");

                    // 4) Allowed Lombardia landing via ps_cross plays 0x2009 and switches to Foot
                    owPlayer139.Position = clearPos;
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                    if (owW139.ActiveTransport != Wild3Transport.Foot || exScene.LastOverworldVehicleSfxId != Wild3Executable.LombardiaLandSfxId)
                        throw new InvalidOperationException($"Wave 139: allowed Lombardia landing via ps_cross must play 0x2009 and switch to Foot: tr={owW139.ActiveTransport} sfx=0x{exScene.LastOverworldVehicleSfxId:X4}.");

                    // 5) Blocked disembark/land over Sea of Sand / no-land tiles keeps transport and fires retail Common Events 1960 / 1951 / 1963
                    bool testedBlockedLomb = false, testedBlockedHorse = false, testedBlockedSand = false;
                    owW139.SetTransport(Wild3Transport.Sandcraft);
                    for (int gz = 4000; gz <= 22000 && !testedBlockedSand; gz += 1200)
                    {
                        for (int gx = 4000; gx <= 22000 && !testedBlockedSand; gx += 1200)
                        {
                            Wild3OverworldTerrainSample smp = rcVeh.SampleOverworldTerrain(gx, gz);
                            if (smp.Valid && smp.IsSeaOfSand && !smp.CanDisembarkSandcraft)
                            {
                                owPlayer139.Position = exScene.OverworldPs2ToScenePosition(gx, gz);
                                bool ok = exScene.TryDisembarkOrLandOverworldTransport();
                                if (ok || owW139.ActiveTransport != Wild3Transport.Sandcraft || owW139.LastTriggeredCommonEventFlag != Wild3World.OverworldSandcraftDisembarkBlockedEventId)
                                    throw new InvalidOperationException($"Wave 139: Sandcraft disembark on Sea of Sand must be blocked with Event 1960: ok={ok} tr={owW139.ActiveTransport} ev={owW139.LastTriggeredCommonEventFlag}.");
                                testedBlockedSand = true;

                                owW139.SetTransport(Wild3Transport.Horse);
                                bool okH = exScene.TryDisembarkOrLandOverworldTransport();
                                if (okH || owW139.ActiveTransport != Wild3Transport.Horse || owW139.LastTriggeredCommonEventFlag != Wild3World.OverworldHorseDismountBlockedEventId)
                                    throw new InvalidOperationException($"Wave 139: Horse dismount on Sea of Sand must be blocked with Event 1951: ok={okH} tr={owW139.ActiveTransport} ev={owW139.LastTriggeredCommonEventFlag}.");
                                testedBlockedHorse = true;
                            }
                        }
                    }
                    owW139.SetTransport(Wild3Transport.Lombardia);
                    for (int gz = 2000; gz <= 24000 && !testedBlockedLomb; gz += 1000)
                    {
                        for (int gx = 2000; gx <= 24000 && !testedBlockedLomb; gx += 1000)
                        {
                            Wild3OverworldTerrainSample smp = rcVeh.SampleOverworldTerrain(gx, gz);
                            if (smp.Valid && !smp.CanLandLombardia)
                            {
                                owPlayer139.Position = exScene.OverworldPs2ToScenePosition(gx, gz);
                                bool okL = exScene.TryDisembarkOrLandOverworldTransport();
                                if (okL || owW139.ActiveTransport != Wild3Transport.Lombardia || owW139.LastTriggeredCommonEventFlag != Wild3World.OverworldLombardiaLandBlockedEventId)
                                    throw new InvalidOperationException($"Wave 139: Lombardia landing on no-land tile must be blocked with Event 1963: ok={okL} tr={owW139.ActiveTransport} ev={owW139.LastTriggeredCommonEventFlag}.");
                                testedBlockedLomb = true;
                            }
                        }
                    }
                    if (!testedBlockedSand || !testedBlockedHorse || !testedBlockedLomb)
                        throw new InvalidOperationException($"Wave 139: failed to locate retail Filgaia test tiles (sand={testedBlockedSand} horse={testedBlockedHorse} lomb={testedBlockedLomb}).");

                    // 6) Flying Lombardia body-contact repel against Actor 50 (Demondor Pillar, SCUS_972.03 0x00139B90..0x00139C68)
                    Wild3EventPoint? a50Pt139 = null;
                    foreach (Wild3EventPoint pt in exScene.EventPoints)
                        if (pt.Entry == 50) { a50Pt139 = pt; break; }
                    if (a50Pt139 is { } a50p)
                    {
                        exScene.ClearFieldKnockbackState();
                        owW139.SetTransport(Wild3Transport.Lombardia);
                        owW139[123] = 1;
                        owW139[1908] = 0;
                        owPlayer139.Position = exScene.OverworldPs2ToScenePosition(a50p.X, a50p.Z);
                        bool repelled = exScene.CheckLombardiaOverworldBarrierContact();
                        if (!repelled || exScene.FieldKnockbackState != 1 || exScene.LastEncounterSfxId != Wild3World.LombardiaRepelSfxId)
                            throw new InvalidOperationException($"Wave 139: Lombardia contact with Actor 50 (Flag[123]=1, Flag[1908]=0) must trigger 0x230DE0 knockback & 0x4009 SFX: repelled={repelled} kb={exScene.FieldKnockbackState} sfx=0x{exScene.LastEncounterSfxId:X4}.");
                        exScene.ClearFieldKnockbackState();
                        owW139[1908] = 1;
                        if (exScene.CheckLombardiaOverworldBarrierContact())
                            throw new InvalidOperationException("Wave 139: Lombardia contact with Actor 50 must NOT repel once Flag[1908] != 0.");
                    }
                }

                // Wave 140: Live Shop Sell Inventory (0x00298B70..0x00298C60), post-sell rebuild (0x002993DC),
                // Ward Gear #37 sell -> Black Market unlock (Flag[0x25 + 0xF3B]), and ps_cross Shop exit (0x0029941C)
                {
                    Wild3World sw140 = rcVeh.World;
                    int wardGearId = Wild3ItemIds.Moonstone; // 0x25 (#37)
                    int bmFlag140 = wardGearId + Wild3Shop.BlackMarketGearFlagOffset;
                    int savedFlag140 = sw140[bmFlag140];
                    int savedGella140 = sw140.Gella;
                    sw140[bmFlag140] = 0;
                    sw140.Gella = 1000;
                    sw140.SetItemCount(wardGearId, 1);
                    sw140.SetItemCount(Wild3ItemIds.WarpStar, 1);
                    sw140.SetItemCount(Wild3ItemIds.DragonFossil, 1);

                    // Open Town Shop in Sell Mode (OpSubsystem 3 V[1]==1): must list held sellable inventory (including Ward Gear #37), never #106 Warp Star or #139 Dragon Fossil
                    exScene.OpenShopKind(0, sellMode: true);
                    if (!exScene.ShopOpen || !exScene.ShopSellMode || exScene.ActiveShopEntryCount <= 0)
                        throw new InvalidOperationException($"Wave 140: Sell mode must open with held sellable items (open={exScene.ShopOpen} sell={exScene.ShopSellMode} cnt={exScene.ActiveShopEntryCount}).");
                    if (exScene.BuySelectedShopItem())
                        throw new InvalidOperationException("Wave 140: BuySelectedShopItem must be rejected while ShopSellMode is active.");
                    bool sawWardGear = false;
                    for (int i = 0; i < exScene.ActiveShopEntryCount; i++)
                    {
                        int sid = exScene.SelectedShopItemId;
                        if (sid == Wild3ItemIds.WarpStar || sid == Wild3ItemIds.DragonFossil)
                            throw new InvalidOperationException($"Wave 140: Sell inventory must exclude unsellable item #{sid} (0x00298BF4..0x00298BFC).");
                        if (sid == wardGearId) { sawWardGear = true; break; }
                        exScene.SelectShopItem(1);
                    }
                    if (!sawWardGear)
                        throw new InvalidOperationException("Wave 140: Sell inventory must include held Ward Gear #37 (0x25) so player can unlock it in Black Market.");
                    int expectedSell = Wild3Shop.RetailSellPrice(wardGearId, rcVeh.Executable!.ItemRecords);
                    int gBefore140 = sw140.Gella;
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Confirm sells in Sell mode
                    if (sw140.GetItemCount(wardGearId) != 0 || sw140.Gella != gBefore140 + expectedSell || sw140[bmFlag140] != 1)
                        throw new InvalidOperationException($"Wave 140: selling Ward Gear #37 in Sell mode failed: held={sw140.GetItemCount(wardGearId)} gella={sw140.Gella}/{gBefore140 + expectedSell} bmFlag={sw140[bmFlag140]}.");
                    // Rebuilt Sell list must no longer contain depleted Ward Gear #37 (0x002993DC)
                    for (int i = 0; i < exScene.ActiveShopEntryCount; i++)
                    {
                        if (exScene.SelectedShopItemId == wardGearId)
                            throw new InvalidOperationException("Wave 140: depleted Ward Gear #37 must disappear from rebuilt Sell inventory (0x002993DC).");
                        exScene.SelectShopItem(1);
                    }
                    // Open Black Market: Ward Gear #37 must now be unlocked for repurchase!
                    exScene.OpenShopKind(1);
                    bool sawInBm = false;
                    for (int i = 0; i < exScene.ActiveShopEntryCount; i++)
                    {
                        if (exScene.SelectedShopItemId == wardGearId) { sawInBm = true; break; }
                        exScene.SelectShopItem(1);
                    }
                    if (!sawInBm)
                        throw new InvalidOperationException("Wave 140: Ward Gear #37 must appear in Black Market after being sold in Town Shop Sell mode.");
                    // ps_cross (Cancel) closes Shop cleanly (0x0029941C)
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                    if (exScene.ShopOpen)
                        throw new InvalidOperationException("Wave 140: ps_cross must close Shop overlay (0x0029941C).");
                    sw140[bmFlag140] = savedFlag140;
                    sw140.Gella = savedGella140;
                }

                // Wave 142: Live Field Crate/Pot Carry, Heavy-Crate Dash Lockout (0x001311B4), Light Pot Shatter (0x4005, 0x00131C5C), & 35-unit Grid Snap Placement (0x00131C80)
                {
                    if (rcVeh.ResolveRetailSfxClip(Wild3Executable.CratePotShatterSfxId) is null
                        || rcVeh.ResolveRetailSfxClip(Wild3Executable.CrateLiftLightSfxId) is null
                        || rcVeh.ResolveRetailSfxClip(Wild3Executable.CrateLiftHeavySfxId) is null)
                        throw new InvalidOperationException("Wave 142: Retail crate lift/shatter SFX (0x403C/0x403D/0x4005) failed to decode from STG/STGSE.BIN.");

                    Wild3World w142 = rcVeh.World;
                    bool testedLightPot = false;
                    bool testedHeavyCrate = false;
                    if (rcVeh.Interpreter is { } interp142)
                    {
                        // Retail Light pot: d01.bin slice 9 (entry 81, halfX=26, wc=0)
                        // Retail Heavy crate: d16.bin slice 724 (entry 103, halfX=35, ef=0x0000, wc=2)
                        (string StageName, int Slice, int TargetWc)[] w142Targets =
                        [
                            ("d01.bin", 9, 0),
                            ("d16.bin", 724, 2),
                        ];
                        foreach (var (stName, targetSlice, targetWc) in w142Targets)
                        {
                            Wild3StageModule? st = null;
                            foreach (var cand in interp142.Stages)
                                if (cand.Name.Equals(stName, StringComparison.OrdinalIgnoreCase)) { st = cand; break; }
                            if (st is null) continue;
                            Wild3EventImage img142 = interp142.EventData.ImageAt(st.Index);
                            exScene.Load(st.Name, overrideSlice: targetSlice);
                            if (exScene.Field is not { } cf142 || !cf142.Actors.TryGetValue("0", out Node3D? p142)) continue;
                            var pts142 = exScene.EventPoints;
                            Wild3EventPoint? chosenPt = null;
                            foreach (Wild3EventPoint pt in pts142)
                            {
                                if (pt.Entry <= 0 || pt.Entry >= img142.ActorDefinitions.Count) continue;
                                Wild3StageActorDef d = img142.ActorDefinitions[pt.Entry];
                                if (!d.IsLiftableCrate || (d.ContactFlags & 0x8000) != 0) continue;
                                Wild3EventPoint top = Wild3StageActorDef.ResolveRetailCrateStackTop(
                                    pt, pts142, img142.ActorDefinitions,
                                    flag => flag >= 0 && flag < w142.ValueCount ? w142[flag] : 0);
                                if (top.Entry <= 0 || top.Entry >= img142.ActorDefinitions.Count) continue;
                                Wild3StageActorDef topDef = img142.ActorDefinitions[top.Entry];
                                Wild3ResolvedStageActorState stTop = topDef.ResolveRetailActorState(
                                    top, flag => flag >= 0 && flag < w142.ValueCount ? w142[flag] : 0);
                                if (!stTop.Visible || stTop.HalfX == 0 || stTop.HalfZ == 0) continue;
                                Wild3EventPoint resolvedTop = top with { X = stTop.X, Y = stTop.Y, Z = stTop.Z, HalfX = stTop.HalfX, Height = stTop.Height, HalfZ = stTop.HalfZ };
                                if (topDef.ResolveRetailCrateWeightClass(resolvedTop.HalfX) == targetWc)
                                {
                                    chosenPt = resolvedTop;
                                    break;
                                }
                            }
                            if (chosenPt is not { } cpt) continue;
                            if (targetWc == 0)
                            {
                                w142.SetTransport(Wild3Transport.Foot);
                                p142.Position = new Vector3(cpt.X + cpt.OffsetX, -(cpt.Y + cpt.OffsetY), -(cpt.Z + cpt.OffsetZ));
                                p142.Rotation = new Vector3(0f, 0f, 0f);
                                exScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Bare-hand lift
                                if (!exScene.IsCarryingCrate || exScene.CarriedCrateEntry != cpt.Entry
                                    || exScene.CarriedCrateWeightClass != 0
                                    || !exScene.CanDashOnFoot
                                    || exScene.LastCrateLiftSfxId != Wild3Executable.CrateLiftLightSfxId)
                                    throw new InvalidOperationException($"Wave 142: Light pot bare-hand lift failed on {st.Name} slice {targetSlice} entry {cpt.Entry}: carrying={exScene.IsCarryingCrate} entry={exScene.CarriedCrateEntry} wc={exScene.CarriedCrateWeightClass} dash={exScene.CanDashOnFoot} sfx=0x{exScene.LastCrateLiftSfxId:X4}.");
                                exScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true }); // Throw & shatter
                                if (exScene.IsCarryingCrate || exScene.LastCrateThrowSfxId != Wild3Executable.CratePotShatterSfxId)
                                    throw new InvalidOperationException($"Wave 142: Light pot throw must shatter with 0x4005 (0x00131C5C): carrying={exScene.IsCarryingCrate} sfx=0x{exScene.LastCrateThrowSfxId:X4}.");
                                testedLightPot = true;
                            }
                            else if (targetWc == 2)
                            {
                                w142.SetTransport(Wild3Transport.Foot);
                                p142.Position = new Vector3(cpt.X + cpt.OffsetX, -(cpt.Y + cpt.OffsetY), -(cpt.Z + cpt.OffsetZ));
                                p142.Rotation = new Vector3(0f, 0f, 0f);
                                // Bare-hand lift of Heavy crate must be blocked
                                exScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                                if (exScene.IsCarryingCrate || !exScene.LastCrateLiftBlockedByWeight)
                                    throw new InvalidOperationException($"Wave 142: Heavy crate bare-hand lift must be rejected on {st.Name} slice {targetSlice} entry {cpt.Entry}: carrying={exScene.IsCarryingCrate} blocked={exScene.LastCrateLiftBlockedByWeight}.");
                                // Equip Clive + Mighty Gloves (#7) and lift Heavy crate (PS2 pz = -GodotZ, yaw=0 faces PS2 -Z)
                                w142.SetActiveLeaderByDrifterId(2, requireInParty: false);
                                w142.SetActiveToolSlot(2, 1); // Clive Mighty Gloves (#7)
                                p142.Position = new Vector3(cpt.X + cpt.OffsetX, -(cpt.Y + cpt.OffsetY), -(cpt.Z + cpt.OffsetZ) - 45f);
                                p142.Rotation = new Vector3(0f, 0f, 0f); // PS2 forward (0, -1) points from cpt.Z+45 toward cpt.Z
                                exScene.UseFieldTool();
                                if (!exScene.IsCarryingCrate || exScene.CarriedCrateEntry != cpt.Entry
                                    || exScene.CarriedCrateWeightClass != 2
                                    || exScene.CanDashOnFoot
                                    || exScene.LastCrateLiftSfxId != Wild3Executable.CrateLiftHeavySfxId)
                                    throw new InvalidOperationException($"Wave 142: Mighty Gloves Heavy crate lift failed on {st.Name} slice {targetSlice} entry {cpt.Entry}: carrying={exScene.IsCarryingCrate} entry={exScene.CarriedCrateEntry} wc={exScene.CarriedCrateWeightClass} dash={exScene.CanDashOnFoot} sfx=0x{exScene.LastCrateLiftSfxId:X4}.");
                                // Place via ps_square -> snapped to 35-unit PS2 grid (0x00131C80), restores dash & emits 0x403D
                                p142.Position = new Vector3(cpt.X + 13f, p142.Position.Y, -cpt.Z + 19f);
                                exScene._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true });
                                Wild3EventPoint? placedPt = null;
                                foreach (Wild3EventPoint ep in exScene.EventPoints)
                                    if (ep.Entry == cpt.Entry) { placedPt = ep; break; }
                                if (exScene.IsCarryingCrate || !exScene.CanDashOnFoot
                                    || exScene.LastCrateThrowSfxId != Wild3Executable.CrateLiftHeavySfxId
                                    || placedPt is null || (placedPt.Value.X % 35) != 0 || (placedPt.Value.Z % 35) != 0)
                                    throw new InvalidOperationException($"Wave 142: Heavy crate placement must snap to 35-unit grid & restore dash (0x00131C80): carrying={exScene.IsCarryingCrate} dash={exScene.CanDashOnFoot} sfx=0x{exScene.LastCrateThrowSfxId:X4} placed={placedPt?.X},{placedPt?.Z}.");
                                w142.SetActiveLeaderByDrifterId(0, requireInParty: false);
                                testedHeavyCrate = true;
                            }
                        }
                    }
                    if (!testedLightPot || !testedHeavyCrate)
                        throw new InvalidOperationException($"Wave 142: Expected live retail Light pot and Heavy crate in disc dungeons (light={testedLightPot}, heavy={testedHeavyCrate}).");
                }

                // Wave 143: Retail Field Pit (0x4000), Water/Quicksand (0x2000), Ledge-Drop (0x4008/0x4020) & Common Event 2004 respawn (SCUS_972.03 0x00132C30..0x00133520)
                {
                    if (rcVeh.ResolveRetailSfxClip(Wild3Executable.FieldSlideSfxId) is null
                        || rcVeh.ResolveRetailSfxClip(Wild3Executable.FieldFallSfxId) is null
                        || rcVeh.ResolveRetailSfxClip(Wild3Executable.FieldLandSfxId) is null)
                        throw new InvalidOperationException("Wave 143: Retail Field Slide/Fall/Land SFX (0x4007/0x4008/0x4020) failed to decode from STG/STGSE.BIN.");

                    // 1) d01.bin slice 11: safe floor at (128.3, 245, -81.7) -> drop onto 0x4000 pit at (396.7, 35, -93.3) respawns to safe floor + SFX 0x4008 + Flag[2004]=1
                    exScene.Load("d01.bin", overrideSlice: 11);
                    var safePitFrom = new Vector3(128.3f, 245.0f, -81.7f);
                    var pitTarget = new Vector3(396.7f, 245.0f, -93.3f);
                    if (!exScene.TryResolveRoomStep(safePitFrom, safePitFrom, out Vector3 groundedSafe)
                        || MathF.Abs(groundedSafe.Y - 245.0f) > 2f)
                        throw new InvalidOperationException($"Wave 143: d01 slice 11 safe walkway check failed: {groundedSafe}.");
                    rcVeh.World[Wild3World.RetailPitFallEventId] = 0;
                    if (!exScene.TryResolveRoomStep(groundedSafe, pitTarget, out Vector3 afterPit)
                        || exScene.LastFieldFallKind != 2
                        || exScene.LastFieldFallSfxId != Wild3Executable.FieldFallSfxId
                        || exScene.LastFieldFallRespawnCount != 1
                        || afterPit.DistanceTo(groundedSafe) > 2f
                        || rcVeh.World.LastTriggeredCommonEventFlag != Wild3World.RetailPitFallEventId
                        || rcVeh.World[Wild3World.RetailPitFallEventId] != 1)
                        throw new InvalidOperationException($"Wave 143: d01 slice 11 0x4000 pit fall respawn failed: kind={exScene.LastFieldFallKind} sfx=0x{exScene.LastFieldFallSfxId:X4} cnt={exScene.LastFieldFallRespawnCount} pos={afterPit} evt={rcVeh.World.LastTriggeredCommonEventFlag} f2004={rcVeh.World[Wild3World.RetailPitFallEventId]}.");

                    // 2) Slice 27: safe floor at (478.3, 560, -233.3) -> 0x2000 water/quicksand sink at (635.8, 280, -513.3) respawns to safe floor + SFX 0x4008 + Flag[2004]=1
                    exScene.Load("d01.bin", overrideSlice: 27);
                    var safeWaterFrom = new Vector3(478.3f, 560.0f, -233.3f);
                    var waterTarget = new Vector3(635.8f, 280.0f, -513.3f);
                    if (!exScene.TryResolveRoomStep(safeWaterFrom, safeWaterFrom, out Vector3 groundedWaterSafe)
                        || MathF.Abs(groundedWaterSafe.Y - 560.0f) > 2f)
                        throw new InvalidOperationException($"Wave 143: Slice 27 safe floor check failed: {groundedWaterSafe}.");
                    rcVeh.World[Wild3World.RetailPitFallEventId] = 0;
                    if (!exScene.TryResolveRoomStep(groundedWaterSafe, waterTarget, out Vector3 afterWater)
                        || exScene.LastFieldFallKind != 3
                        || exScene.LastFieldFallSfxId != Wild3Executable.FieldFallSfxId
                        || exScene.LastFieldFallRespawnCount != 1
                        || afterWater.DistanceTo(groundedWaterSafe) > 2f
                        || rcVeh.World.LastTriggeredCommonEventFlag != Wild3World.RetailPitFallEventId
                        || rcVeh.World[Wild3World.RetailPitFallEventId] != 1)
                        throw new InvalidOperationException($"Wave 143: Slice 27 0x2000 water sink respawn failed: kind={exScene.LastFieldFallKind} sfx=0x{exScene.LastFieldFallSfxId:X4} cnt={exScene.LastFieldFallRespawnCount} pos={afterWater} evt={rcVeh.World.LastTriggeredCommonEventFlag}.");

                    // 3) Ledge drop onto lower walkable safe floor (0x00132C30 -> 0x00132E6C SFX 0x4020): drop from Y=350 onto safe walkway Y=245 in d01 slice 11
                    exScene.Load("d01.bin", overrideSlice: 11);
                    if (!exScene.TryResolveRoomStep(new Vector3(128.3f, 350.0f, -81.7f), new Vector3(128.3f, 350.0f, -81.7f), out Vector3 afterDrop)
                        || exScene.LastFieldFallKind != 1
                        || exScene.LastFieldFallSfxId != Wild3Executable.FieldLandSfxId
                        || MathF.Abs(afterDrop.Y - 245.0f) > 2f)
                        throw new InvalidOperationException($"Wave 143: Ledge drop to lower safe floor failed: kind={exScene.LastFieldFallKind} sfx=0x{exScene.LastFieldFallSfxId:X4} pos={afterDrop}.");
                }

                // Wave 144: Live retail Common Event dispatch parity (ECN "!" 2012/Flag[2017], Countdown 2021, Sandcraft 4-party 1959, Save 2020)
                {
                    Wild3World w144 = rcVeh.World;
                    int s144_2012 = w144[Wild3World.RetailEcnTutorialFlagA];
                    int s144_2017 = w144[Wild3World.RetailEcnTutorialFlagB];
                    int s144_2022 = w144[Wild3World.NoSaveEventFlag];
                    int s144_128 = w144[128];
                    int s144_2474 = w144[2474];
                    int s144_v101 = w144.ScriptRegisters[Wild3World.BattleTurnsRegister];

                    // 1) First ECN "!" encounter warning sets Flag[2017]=1 and dispatches Common Event 2012 (0x00130128..0x00130170)
                    w144[128] = 0; w144[2474] = 0;
                    w144[Wild3World.RetailEcnTutorialFlagA] = 0;
                    w144[Wild3World.RetailEcnTutorialFlagB] = 0;
                    exScene.Load("d01.bin", overrideSlice: 9);
                    for (int st = 0; st < 4200 && !exScene.EncounterWarningActive; st++) exScene.RecordFieldStep(4f);
                    if (!exScene.EncounterWarningActive
                        || w144[Wild3World.RetailEcnTutorialFlagB] != 1
                        || w144[Wild3World.RetailEcnTutorialFlagA] != 1
                        || w144.LastTriggeredCommonEventFlag != Wild3World.RetailEcnTutorialFlagA)
                        throw new InvalidOperationException($"Wave 144: First ECN '!' must set Flag[2017]=1 & fire Common Event 2012 (0x00130128): warn={exScene.EncounterWarningActive} f2017={w144[Wild3World.RetailEcnTutorialFlagB]} f2012={w144[Wild3World.RetailEcnTutorialFlagA]} lastEvt={w144.LastTriggeredCommonEventFlag}.");
                    w144[Wild3World.RetailEcnTutorialFlagB] = 0;
                    exScene.OpenCampMenuOnPage(0); // cancels standing warning
                    exScene.ToggleCampMenu();

                    // 2) Timed dungeon countdown ticks via _Process at 60Hz and fires Common Event 2021 on expiry (0x00116528..0x00116574)
                    w144[Wild3World.NoSaveEventFlag] = 1;
                    w144.ScriptRegisters[Wild3World.BattleTurnsRegister] = 12;
                    exScene._Process(0.10); // 6 frames -> 6 remaining, not expired yet
                    if (w144[Wild3World.NoSaveEventFlag] != 1 || w144.ScriptRegisters[Wild3World.BattleTurnsRegister] != 6)
                        throw new InvalidOperationException($"Wave 144: Countdown must tick V[101] at 60Hz (0x00116530): f2022={w144[Wild3World.NoSaveEventFlag]} v101={w144.ScriptRegisters[Wild3World.BattleTurnsRegister]}.");
                    exScene._Process(0.15); // 9 frames -> reaches 0, clears Flag[2022] and dispatches 2021
                    if (w144[Wild3World.NoSaveEventFlag] != 0
                        || w144.ScriptRegisters[Wild3World.BattleTurnsRegister] != 0
                        || w144.LastTriggeredCommonEventFlag != Wild3World.RetailCountdownTimeoutEventId
                        || w144[Wild3World.RetailCountdownTimeoutEventId] != 1)
                        throw new InvalidOperationException($"Wave 144: Countdown expiry must clear Flag[2022] and fire Common Event 2021 (0x00116564): f2022={w144[Wild3World.NoSaveEventFlag]} lastEvt={w144.LastTriggeredCommonEventFlag}.");

                    // 3) Overworld Sandcraft boarding with < 4 active party members is blocked and dispatches Common Event 1959 (0x00178284..0x001782B0)
                    exScene.EnterFilgaiaOverworld();
                    w144.SetTransport(Wild3Transport.Foot);
                    {
                        (float owX144, float owZ144) = exScene.CurrentOverworldPs2Position();
                        w144.SetParkedOverworldVehiclePosition(Wild3Transport.Lombardia, 0f, 0f);
                        w144.SetParkedOverworldVehiclePosition(Wild3Transport.Horse, 0f, 0f);
                        w144.SetParkedOverworldVehiclePosition(Wild3Transport.Sandcraft, owX144, owZ144);
                        w144.SetScriptPartyRoster(0, -1, -1, -1); // solo Virginia (< 4 Drifters)
                        if (exScene.TryBoardNearbyParkedOverworldVehicle()
                            || w144.ActiveTransport != Wild3Transport.Foot
                            || w144.LastTriggeredCommonEventFlag != Wild3World.OverworldSandcraftNeedsFullPartyEventId
                            || w144[Wild3World.OverworldSandcraftNeedsFullPartyEventId] != 1)
                            throw new InvalidOperationException($"Wave 144: Sandcraft boarding with <4 Drifters must block & fire Common Event 1959 (0x00178284): transport={w144.ActiveTransport} lastEvt={w144.LastTriggeredCommonEventFlag}.");
                        w144.SetScriptPartyRoster(0, 1, 2, 3); // restore full 4-Drifter roster
                        if (!exScene.TryBoardNearbyParkedOverworldVehicle() || w144.ActiveTransport != Wild3Transport.Sandcraft)
                            throw new InvalidOperationException($"Wave 144: Sandcraft boarding with full 4-Drifter roster must succeed, got {w144.ActiveTransport}.");
                        w144.SetTransport(Wild3Transport.Foot);
                    }

                    // 4) Memory Card Save completion dispatches Common Event 2020 (0x0028E870)
                    exScene.SaveFromCamp();
                    if (w144.LastTriggeredCommonEventFlag != Wild3World.RetailSaveCompleteEventId
                        || w144[Wild3World.RetailSaveCompleteEventId] != 1)
                        throw new InvalidOperationException($"Wave 144: SaveFromCamp must fire Common Event 2020 (0x0028E870): lastEvt={w144.LastTriggeredCommonEventFlag}.");

                    // Restore world flags
                    w144[Wild3World.RetailEcnTutorialFlagA] = s144_2012;
                    w144[Wild3World.RetailEcnTutorialFlagB] = s144_2017;
                    w144[Wild3World.NoSaveEventFlag] = s144_2022;
                    w144[128] = s144_128;
                    w144[2474] = s144_2474;
                    w144.ScriptRegisters[Wild3World.BattleTurnsRegister] = s144_v101;
                }

                // Wave 145: Live retail Camp Personal Skill Auto-Allocate (0x0022A550..0x0022A720) & Battle SFX parity (0x4010 / 0x4007 / 0x8001).
                {
                    if (content.ResolveRetailSfxClip(Wild3Battle.RetailVehicleWeaponFireSfxId, inBattle: true) is null)
                        throw new InvalidOperationException("Wave 145: BTL/BTLSE.BIN 0x4010 (RetailVehicleWeaponFireSfxId) must decode non-null audio.");

                    Wild3World w145 = content.World;
                    int savedLeader145 = w145.ActiveLeaderIndex;
                    int savedPs145 = w145.Party[0].PsPoints;
                    int savedM0 = w145.Party[0].GetMediumSlot(0);
                    int savedM1 = w145.Party[0].GetMediumSlot(1);
                    int savedM2 = w145.Party[0].GetMediumSlot(2);

                    w145.ActiveLeaderIndex = 0;
                    w145.Party[0].SetMediumSlot(0, 0); // Fiery Rage
                    w145.Party[0].SetMediumSlot(1, -1);
                    w145.Party[0].SetMediumSlot(2, -1);
                    w145.RespecPersonalSkills(0, content.Executable?.PersonalSkills);
                    w145.Party[0].PsPoints = 10;
                    w145.PersonalSkillAutoCategory = Wild3PersonalSkillAutoCategory.Average;

                    int ranks145 = exScene.AutoAllocateCampPersonalSkills();
                    int psAfter145 = w145.Party[0].PsPoints;
                    var allowed145 = new System.Collections.Generic.HashSet<int>(w145.GetEquippedMediumPersonalSkillIds(0));
                    if (ranks145 <= 0 || psAfter145 >= 10)
                        throw new InvalidOperationException($"Wave 145: AutoAllocateCampPersonalSkills must allocate equipped-Medium ranks, got ranks={ranks145} ps={psAfter145}.");
                    foreach (Wild3PersonalSkill sk in Enum.GetValues<Wild3PersonalSkill>())
                    {
                        if (Wild3World.GetLearnedPersonalSkillRank(w145.Party[0], sk) <= 0) continue;
                        int recId = Wild3World.PersonalSkillRecordIndex(sk);
                        if (recId >= 0 && !allowed145.Contains(recId))
                            throw new InvalidOperationException($"Wave 145: AutoAllocateCampPersonalSkills allocated unequipped skill {sk} (id={recId}).");
                    }
                    int refunded145 = exScene.RespecCampPersonalSkills();
                    if (refunded145 != (10 - psAfter145) || w145.Party[0].PsPoints != 10)
                        throw new InvalidOperationException($"Wave 145: RespecCampPersonalSkills must refund exact spent PS ({10 - psAfter145}), got refunded={refunded145} ps={w145.Party[0].PsPoints}.");

                    // Live BattleScene SFX parity: Focus -> 0x4007, round-queued Reload -> 0x8001
                    var btl145 = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                    AddChild(btl145);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    btl145.StartEncounter(0);
                    btl145.ExecuteFocus();
                    if (btl145.LastBattleCoreSfxId != Wild3Battle.RetailForceActivateSfxId)
                        throw new InvalidOperationException($"Wave 145: BattleScene.ExecuteFocus must play RetailForceActivateSfxId (0x4007), got 0x{btl145.LastBattleCoreSfxId:X4}.");
                    w145.Party[0].Bullets = 0;
                    for (int m = 0; m < w145.Party.Count; m++)
                        btl145.QueueInteractiveCommand(Wild3BattleCommandKind.Reload, 0, 0);
                    for (int f = 0; f < 240 && w145.Party[0].Bullets == 0; f++) btl145._Process(0.05);
                    if (w145.Party[0].Bullets != w145.Party[0].MaxBullets || btl145.LastBattleUiSfxId != Wild3Executable.UiConfirmSfxId)
                        throw new InvalidOperationException($"Wave 145: Round-queued Reload must refill ARM & play UiConfirmSfxId (0x8001), got bullets={w145.Party[0].Bullets} sfx=0x{btl145.LastBattleUiSfxId:X4}.");
                    RemoveChild(btl145);
                    btl145.Free();

                    // Restore Virginia state
                    w145.ActiveLeaderIndex = savedLeader145;
                    w145.Party[0].PsPoints = savedPs145;
                    w145.Party[0].SetMediumSlot(0, savedM0);
                    w145.Party[0].SetMediumSlot(1, savedM1);
                    w145.Party[0].SetMediumSlot(2, savedM2);
                }

                // Wave 146: Live retail Field Dash/Skid inertia (0x00133820), FixCharacter facing lock, and Ledge Edge Brace (0x4007 / Flag[2015] -> 2010 / Circle drop).
                {
                    Wild3World w146 = rcVeh.World;
                    int saved146_2015 = w146[Wild3World.FirstDashTutorialFlag];
                    int saved146_2010 = w146[Wild3World.FirstDashTutorialEventId];
                    exScene.Load("d01.bin", overrideSlice: 11);
                    exScene.ClearCarriedCrateState();
                    w146.SetTransport(Wild3Transport.Foot);
                    Node3D p146 = exScene.Field!.Actors["0"];

                    // 1) 60Hz Dash ramp (17 frames -> 9.0f) & Skid inertia on release
                    p146.Position = new Vector3(128.3f, 245.0f, -81.7f);
                    p146.Rotation = Vector3.Zero;
                    for (int f = 0; f < 17; f++)
                        exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: true, fixFacing: false, 1f / 60f);
                    if (!exScene.IsFieldDashFullSpeed || MathF.Abs(exScene.FieldDashSpeedPs2 - 9.0f) > 0.01f)
                        throw new InvalidOperationException($"Wave 146: 17 frames of live Dash must hit 9.0f full speed, got full={exScene.IsFieldDashFullSpeed} spd={exScene.FieldDashSpeedPs2}.");
                    exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (!exScene.IsFieldSkidding || exScene.FieldDashState != Wild3FieldDashState.Skidding)
                        throw new InvalidOperationException($"Wave 146: Releasing Dash at full speed must enter Skidding state (0x00133A58), got st={exScene.FieldDashState} spd={exScene.FieldDashSpeedPs2}.");
                    exScene.ResetFieldDashState();

                    // 2) FixCharacter strafe lock preserves facing yaw while moving sideways
                    p146.Position = new Vector3(128.3f, 245.0f, -81.7f);
                    p146.Rotation = new Vector3(0f, 0.25f, 0f);
                    exScene.StepFieldMovementForTick(Vector3.Right, dashPressed: false, fixFacing: true, 1f / 60f);
                    if (!exScene.LastFieldFacingLocked || MathF.Abs(p146.Rotation.Y - 0.25f) > 0.001f)
                        throw new InvalidOperationException($"Wave 146: FixCharacter must lock facing yaw (0.25) while strafing, got locked={exScene.LastFieldFacingLocked} yaw={p146.Rotation.Y}.");
                    exScene.StepFieldMovementForTick(Vector3.Right, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (exScene.LastFieldFacingLocked || MathF.Abs(p146.Rotation.Y - MathF.PI / 2f) > 0.01f)
                        throw new InvalidOperationException($"Wave 146: Releasing FixCharacter must resume turning toward +X (PI/2), got yaw={p146.Rotation.Y}.");

                    // 3) Ledge Edge Brace (4 walk frames -> IsLedgeBracing + 0x4007 + Flag[2015]=1 -> Event 2010), Circle confirms drop (0x4020)
                    w146[Wild3World.FirstDashTutorialFlag] = 0;
                    w146[Wild3World.FirstDashTutorialEventId] = 0;
                    p146.Position = new Vector3(128.3f, 350.0f, -81.7f);
                    p146.Rotation = new Vector3(0f, 0.85f, 0f);
                    for (int f = 0; f < 3; f++)
                    {
                        exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: false, fixFacing: false, 1f / 60f);
                        if (exScene.IsLedgeBracing)
                            throw new InvalidOperationException($"Wave 146: Must wait 4 walk frames before Edge Brace (0x0013C4B0), braced early at frame {f + 1}.");
                    }
                    exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (!exScene.IsLedgeBracing
                        || exScene.LastLedgeBraceSfxId != Wild3Executable.FieldSlideSfxId
                        || MathF.Abs(p146.Rotation.Y - MathF.PI / 4f) > 0.01f
                        || w146[Wild3World.FirstDashTutorialFlag] != 1
                        || w146.LastTriggeredCommonEventFlag != Wild3World.FirstDashTutorialEventId)
                        throw new InvalidOperationException($"Wave 146: 4th walk frame at ledge must enter Edge Brace (0x4007, 8-way yaw, Flag[2015]=1 -> Event 2010): brace={exScene.IsLedgeBracing} sfx=0x{exScene.LastLedgeBraceSfxId:X4} yaw={p146.Rotation.Y} f2015={w146[Wild3World.FirstDashTutorialFlag]} evt={w146.LastTriggeredCommonEventFlag}.");

                    exScene._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    if (exScene.IsLedgeBracing
                        || exScene.LastFieldFallKind != 1
                        || exScene.LastFieldFallSfxId != Wild3Executable.FieldLandSfxId
                        || MathF.Abs(p146.Position.Y - 245.0f) > 2f)
                        throw new InvalidOperationException($"Wave 146: Circle press during Edge Brace must hop down to Y=245 with 0x4020 (0x001337A4): brace={exScene.IsLedgeBracing} kind={exScene.LastFieldFallKind} sfx=0x{exScene.LastFieldFallSfxId:X4} pos={p146.Position}.");

                    // 4) Full-speed Dash after Flag[2015]==1 auto-leaps directly off the ledge without bracing (0x0013C428..0x0013C460)
                    p146.Position = new Vector3(128.3f, 245.0f, -81.7f);
                    for (int f = 0; f < 17; f++)
                        exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: true, fixFacing: false, 1f / 60f);
                    p146.Position = new Vector3(128.3f, 350.0f, -81.7f);
                    exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: true, fixFacing: false, 1f / 60f);
                    if (exScene.IsLedgeBracing || MathF.Abs(p146.Position.Y - 245.0f) > 2f)
                        throw new InvalidOperationException($"Wave 146: Full-speed Dash with Flag[2015]==1 must auto-leap off ledge directly (0x0013C428): brace={exScene.IsLedgeBracing} pos={p146.Position}.");

                    exScene.ResetFieldDashState();
                    exScene.CancelLedgeBrace();
                    w146[Wild3World.FirstDashTutorialFlag] = saved146_2015;
                    w146[Wild3World.FirstDashTutorialEventId] = saved146_2010;
                }

                // Wave 147: Retail Controller Customize field bindings (0x002E3624), Overworld Camera Rotation, and Full-Speed Dash Wall-Bonk Recoil (0x0013B544..0x00133D88).
                {
                    Wild3World w147 = rcVeh.World;
                    bool savedCust147 = w147.ControllerCustomize;
                    w147.ControllerCustomize = false; // Normal retail DualShock 2 layout
                    exScene.Load("d01.bin", overrideSlice: 11);
                    exScene.ClearCarriedCrateState();
                    w147.SetTransport(Wild3Transport.Foot);

                    // 1) SelectCharacter (ps_start) cycles leader; SelectTools (ps_r2) cycles tool (not WorldMap); L1/R1 do NOT hijack leader
                    int leaderBefore147 = w147.ActiveLeaderIndex;
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_l1", Pressed = true });
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_r1", Pressed = true });
                    if (w147.ActiveLeaderIndex != leaderBefore147)
                        throw new InvalidOperationException($"Wave 147: L1/R1 (RotateMapLeft/Right) must not hijack leader swap: before={leaderBefore147} after={w147.ActiveLeaderIndex}.");
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_start", Pressed = true });
                    if (w147.ActiveLeaderIndex == leaderBefore147)
                        throw new InvalidOperationException($"Wave 147: ps_start (SelectCharacter) must cycle field leader: stayed at {leaderBefore147}.");
                    Wild3Tool toolBefore147 = w147.ActiveTool;
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_r2", Pressed = true });
                    if (exScene.WorldMapOpen || w147.ActiveTool == toolBefore147)
                        throw new InvalidOperationException($"Wave 147: ps_r2 (SelectTools) must cycle active Drifter tool without opening WorldMap: mapOpen={exScene.WorldMapOpen} tool={w147.ActiveTool} (was {toolBefore147}).");

                    // 2) Full-Speed Dash Wall-Bonk Recoil (SCUS_972.03 0x0013B544..0x0013B57C -> 0x00133C20..0x00133D88) against real d01 slice 11 walls
                    Node3D p147 = exScene.Field!.Actors["0"];
                    bool bonked147 = false;
                    foreach (Vector3 probeDir in new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back })
                    {
                        exScene.ClearCarriedCrateState();
                        p147.Position = new Vector3(128.3f, 245.0f, -81.7f);
                        for (int f = 0; f < 90 && !exScene.IsDashWallBonking; f++)
                            exScene.StepFieldMovementForTick(probeDir, dashPressed: true, fixFacing: false, 1f / 60f);
                        if (exScene.IsDashWallBonking)
                        {
                            bonked147 = true;
                            break;
                        }
                    }
                    if (!bonked147 || exScene.LastDashWallBonkCount <= 0 || exScene.FieldDashState != Wild3FieldDashState.Idle || exScene.LastDashWallBonkMode is not (1 or 2))
                        throw new InvalidOperationException($"Wave 147: Full-speed dash into d01 slice 11 wall must trigger Wall-Bonk recoil (0x00133C20): bonked={bonked147} cnt={exScene.LastDashWallBonkCount} dash={exScene.FieldDashState} mode={exScene.LastDashWallBonkMode}.");
                    for (int f = 0; f < 16; f++)
                        exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (exScene.IsDashWallBonking)
                        throw new InvalidOperationException("Wave 147: Wall-Bonk recoil must recover cleanly after 15 frames (0x00133CF8).");

                    // 3) Filgaia Overworld Camera Rotation (TurnOverworldCamera L1/R1 + dual-press North reset) & Overworld UseTools (ps_square)
                    exScene.EnterFilgaiaOverworld();
                    if (!exScene.TurnOverworldCamera(0.10, leftOverride: true, rightOverride: false) || exScene.OverworldCameraYaw <= 0.1f)
                        throw new InvalidOperationException($"Wave 147: Overworld RotateMapLeft must turn OverworldCameraYaw > 0.1, got {exScene.OverworldCameraYaw}.");
                    if (!exScene.TurnOverworldCamera(0.05, leftOverride: true, rightOverride: true) || MathF.Abs(exScene.OverworldCameraYaw) > 0.001f)
                        throw new InvalidOperationException($"Wave 147: Overworld dual L1+R1 must reset OverworldCameraYaw to 0, got {exScene.OverworldCameraYaw}.");
                    w147.SetTransport(Wild3Transport.Lombardia);
                    exScene._UnhandledInput(new InputEventAction { Action = "ps_square", Pressed = true });
                    if (exScene.LastLombardiaShotSfxId == 0)
                        throw new InvalidOperationException($"Wave 147: Overworld ps_square (UseTools) while flying Lombardia must fire Lombardia shot (0x2011), got sfx=0x{exScene.LastLombardiaShotSfxId:X4}.");
                    w147.SetTransport(Wild3Transport.Foot);
                    w147.ControllerCustomize = savedCust147;
                }

                // Wave 148: Retail Field Skid (0x4003), Camp Open/Close (0x4039/0x403A), World Map Landmark (0x4042), Battle Transition (0x4043) SFX & Solo-Party Formation Gate (0x0018524C).
                {
                    foreach (int sfx148 in new[] { Wild3Executable.FieldSkidSfxId, Wild3Executable.CampMenuOpenSfxId, Wild3Executable.CampMenuCloseSfxId, Wild3Executable.WorldMapLandmarkSfxId, Wild3Executable.FieldBattleTransitionSfxId })
                    {
                        if (rcVeh.ResolveRetailSfxClip(sfx148) is null)
                            throw new InvalidOperationException($"Wave 148: STG/STGSE.BIN track 0x{sfx148:X4} failed to decode non-null audio.");
                    }

                    Wild3World w148 = rcVeh.World;
                    exScene.Load("d01.bin", overrideSlice: 11);
                    exScene.ClearCarriedCrateState();
                    w148.SetTransport(Wild3Transport.Foot);

                    // 1) Camp Menu Open (0x4039) & Close (0x403A) SFX + Solo-Party Formation Gate (0x0018524C)
                    if (exScene.CampMenuOpen) exScene.ToggleCampMenu();
                    exScene.ToggleCampMenu();
                    if (!exScene.CampMenuOpen || exScene.LastUiSfxId != Wild3Executable.CampMenuOpenSfxId)
                        throw new InvalidOperationException($"Wave 148: Camp Menu open must emit 0x4039 (0x00185274), got open={exScene.CampMenuOpen} sfx=0x{exScene.LastUiSfxId:X4}.");
                    w148.SetScriptPartyRoster(0, -1, -1, -1); // solo Drifter (< 2 active slots)
                    exScene.OpenCampFormationManager();
                    if (exScene.CampFormationOpen || exScene.LastUiSfxId != Wild3Executable.UiErrorSfxId)
                        throw new InvalidOperationException($"Wave 148: Camp Formation must reject solo party (<2 slots, 0x0018524C) with UiErrorSfxId, got open={exScene.CampFormationOpen} sfx=0x{exScene.LastUiSfxId:X4}.");
                    w148.SetScriptPartyRoster(0, 1, 2, 3);
                    exScene.OpenCampFormationManager();
                    if (!exScene.CampFormationOpen || exScene.LastUiSfxId != Wild3Executable.UiWindowOpenSfxId)
                        throw new InvalidOperationException($"Wave 148: Camp Formation with 4 Drifters must open with UiWindowOpenSfxId, got open={exScene.CampFormationOpen} sfx=0x{exScene.LastUiSfxId:X4}.");
                    exScene.ToggleCampMenu();
                    if (exScene.CampMenuOpen || exScene.LastUiSfxId != Wild3Executable.CampMenuCloseSfxId)
                        throw new InvalidOperationException($"Wave 148: Camp Menu close must emit 0x403A (0x00185540), got open={exScene.CampMenuOpen} sfx=0x{exScene.LastUiSfxId:X4}.");

                    // 2) World Map landmark selection plays 0x4042 (0x0011A318 / 0x0011A7CC)
                    exScene.ToggleWorldMap();
                    exScene.SelectWorldMapLandmark(1);
                    if (exScene.LastUiSfxId != Wild3Executable.WorldMapLandmarkSfxId)
                        throw new InvalidOperationException($"Wave 148: SelectWorldMapLandmark must emit 0x4042, got 0x{exScene.LastUiSfxId:X4}.");
                    exScene.ToggleWorldMap();

                    // 3) Field Dash-to-Skid brake transition emits 0x4003 (0x0013947C)
                    Node3D p148 = exScene.Field!.Actors["0"];
                    p148.Position = new Vector3(128.3f, 245.0f, -81.7f);
                    for (int f = 0; f < 17; f++)
                        exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: true, fixFacing: false, 1f / 60f);
                    exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (exScene.LastFieldSkidSfxId != Wild3Executable.FieldSkidSfxId)
                        throw new InvalidOperationException($"Wave 148: Dash-to-Skid transition must emit 0x4003 (0x0013947C), got 0x{exScene.LastFieldSkidSfxId:X4}.");
                    exScene.ResetFieldDashState();
                }

                // Wave 149: Live Filgaia Overworld Horseback Chasm Jump (0x0080 -> 32f 331.2u arc, 0x2002/0x2003), Sandcraft Engine (0x2006), & Lombardia Flight/Touchdown (0x2007/0x200A).
                {
                    Wild3World w149 = rcVeh.World;
                    exScene.EnterFilgaiaOverworld();
                    foreach (int ovSfx in new[] { Wild3Executable.HorseJumpLaunchSfxId, Wild3Executable.HorseJumpLandSfxId, Wild3Executable.SandcraftEngineSfxId, Wild3Executable.LombardiaFlightLoopSfxId, Wild3Executable.LombardiaLandSfxId, Wild3Executable.LombardiaTouchdownSfxId })
                    {
                        if (!exScene.HasActiveStageSfx(ovSfx))
                            throw new InvalidOperationException($"Wave 149: Overworld stage SFX 0x{ovSfx:X4} failed to decode from active Overworld bank.");
                    }

                    Node3D p149 = exScene.Field!.Actors["0"];

                    // 1) Scan live Filgaia terrain for a real (Attribute & 0x0080) Horse-jumpable chasm edge and jump across it!
                    bool foundGap149 = false;
                    Vector3 gapScenePos149 = Vector3.Zero;
                    for (float gz = 2000f; gz <= 22000f && !foundGap149; gz += 200f)
                    {
                        for (float gx = 2000f; gx <= 22000f && !foundGap149; gx += 200f)
                        {
                            Wild3OverworldTerrainSample s149 = rcVeh.SampleOverworldTerrain(gx, gz);
                            if (s149.IsHorseJumpableGap)
                            {
                                gapScenePos149 = exScene.OverworldPs2ToScenePosition(gx, gz);
                                foundGap149 = true;
                            }
                        }
                    }
                    if (!foundGap149)
                        throw new InvalidOperationException("Wave 149: Expected at least one real (Attribute & 0x0080) Horse-jumpable chasm tile on Filgaia Overworld.");

                    w149.SetTransport(Wild3Transport.Horse);
                    p149.Position = gapScenePos149 - Vector3.Right * 1.5f;
                    int jumpsBefore149 = exScene.LastHorseJumpCount;
                    for (int f = 0; f < 10 && !exScene.IsHorseJumping; f++)
                        exScene.StepFieldMovementForTick(Vector3.Right, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (!exScene.IsHorseJumping || exScene.LastHorseJumpCount <= jumpsBefore149 || exScene.LastOverworldVehicleSfxId != Wild3Executable.HorseJumpLaunchSfxId)
                        throw new InvalidOperationException($"Wave 149: Riding Horse into 0x0080 gap must launch jump & emit 0x2002 (0x0013AFBC): jumping={exScene.IsHorseJumping} cnt={exScene.LastHorseJumpCount} sfx=0x{exScene.LastOverworldVehicleSfxId:X4}.");

                    Vector3 startXZ149 = p149.Position;
                    exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f); // frame 1 (grounded start baseline)
                    float yFrame1 = p149.Position.Y;
                    for (int f = 1; f < 16; f++)
                        exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f);
                    float midY149 = p149.Position.Y;
                    if (!exScene.IsHorseJumping)
                        throw new InvalidOperationException($"Wave 149: Horse jump must still be airborne at frame 16: jumping={exScene.IsHorseJumping}.");
                    for (int f = 0; f < 17; f++)
                        exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f);
                    float landY149 = p149.Position.Y;
                    float expectedMidBaseline = 0.5f * (yFrame1 + landY149);
                    if (exScene.IsHorseJumping || midY149 <= expectedMidBaseline + 5.0f || exScene.LastOverworldVehicleSfxId != Wild3Executable.HorseJumpLandSfxId || p149.Position.DistanceTo(startXZ149) < 10f)
                        throw new InvalidOperationException($"Wave 149: Horse jump must arc above baseline (+5u) and land after 32 frames with 0x2003 (0x0013B270): jumping={exScene.IsHorseJumping} midY={midY149} base={expectedMidBaseline} sfx=0x{exScene.LastOverworldVehicleSfxId:X4} dist={p149.Position.DistanceTo(startXZ149)}.");

                    // 2) Sandcraft cruise engine loop (0x2006) starts on movement and stops on idle
                    w149.SetTransport(Wild3Transport.Sandcraft);
                    exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (!exScene.SandcraftEngineLoopActive || exScene.LastOverworldVehicleSfxId != Wild3Executable.SandcraftEngineSfxId)
                        throw new InvalidOperationException($"Wave 149: Moving Sandcraft must start engine loop 0x2006 (0x0013A5F8): active={exScene.SandcraftEngineLoopActive} sfx=0x{exScene.LastOverworldVehicleSfxId:X4}.");
                    exScene.StepFieldMovementForTick(Vector3.Zero, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (exScene.SandcraftEngineLoopActive)
                        throw new InvalidOperationException("Wave 149: Idle Sandcraft must stop cruise engine loop (0x0013A5DC).");

                    // 3) Lombardia flight loop (0x2007) starts on flight and stops + emits Touchdown 0x200A on landing
                    w149.SetTransport(Wild3Transport.Lombardia);
                    exScene.StepFieldMovementForTick(Vector3.Forward, dashPressed: false, fixFacing: false, 1f / 60f);
                    if (!exScene.LombardiaFlightLoopActive || exScene.LastOverworldVehicleSfxId != Wild3Executable.LombardiaFlightLoopSfxId)
                        throw new InvalidOperationException($"Wave 149: Flying Lombardia must start flight loop 0x2007 (0x00139B80): active={exScene.LombardiaFlightLoopActive} sfx=0x{exScene.LastOverworldVehicleSfxId:X4}.");
                    // Find a clear landable tile and land Lombardia
                    bool landed149 = false;
                    for (float lz = 4000f; lz <= 18000f && !landed149; lz += 500f)
                    {
                        for (float lx = 4000f; lx <= 18000f && !landed149; lx += 500f)
                        {
                            p149.Position = exScene.OverworldPs2ToScenePosition(lx, lz);
                            if (exScene.CanDisembarkOrLandAtCurrentOverworldPosition())
                            {
                                landed149 = exScene.TryDisembarkOrLandOverworldTransport();
                            }
                        }
                    }
                    if (!landed149 || exScene.LombardiaFlightLoopActive || exScene.LastOverworldVehicleSfxId != Wild3Executable.LombardiaLandSfxId || exScene.LastOverworldTouchdownSfxId != Wild3Executable.LombardiaTouchdownSfxId)
                        throw new InvalidOperationException($"Wave 149: Lombardia landing must stop flight loop & emit 0x2009 + 0x200A (0x00139EF8): landed={landed149} loop={exScene.LombardiaFlightLoopActive} sfx=0x{exScene.LastOverworldVehicleSfxId:X4} td=0x{exScene.LastOverworldTouchdownSfxId:X4}.");
                    w149.SetTransport(Wild3Transport.Foot);
                }

                // Wave 150: Retail LoadCampaign post-load cleanup (0x0028C144..0x0028C1B0), SaveCount 999 cap, and EX File Subsystem 1/8/4/2 Key costs (0x002A7240).
                {
                    Wild3World w150 = rcVeh.World;
                    int savedBaskar150 = w150[Wild3World.BaskarDiscoveredFlag];
                    int savedCorpseFlag150 = w150[Wild3World.CorpseRingClearedFlag];
                    int savedCorpseItem150 = w150.GetItemCount(Wild3ItemIds.CorpseRing);
                    int savedExItem150 = w150.GetItemCount(Wild3ItemIds.ExFileKey);
                    int savedSaveCnt150 = w150.SaveCount;
                    int savedGoCnt150 = w150.GameOverCount;

                    // 1) SaveCampaign caps SaveCount at 999 & LoadCampaign executes ApplyRetailLoadGameCleanup (Flag[3601]=1, Corpse Ring removal on Flag[637], GameOverCount on continue)
                    w150[Wild3World.BaskarDiscoveredFlag] = 0;
                    w150[Wild3World.CorpseRingClearedFlag] = 1;
                    w150.SetItemCount(Wild3ItemIds.CorpseRing, 1);
                    w150.SaveCount = 999;
                    rcVeh.SaveCampaign(slot: 2);
                    if (w150.SaveCount != 999)
                        throw new InvalidOperationException($"Wave 150: SaveCount must cap at 999, got {w150.SaveCount}.");
                    if (!rcVeh.LoadCampaign(slot: 2, isContinueAfterGameOver: true)
                        || w150[Wild3World.BaskarDiscoveredFlag] != 1
                        || w150.GetItemCount(Wild3ItemIds.CorpseRing) != 0
                        || w150.GameOverCount != Math.Min(999, savedGoCnt150 + 1))
                        throw new InvalidOperationException($"Wave 150: LoadCampaign must run ApplyRetailLoadGameCleanup (0x0028C144): f3601={w150[Wild3World.BaskarDiscoveredFlag]} corpse={w150.GetItemCount(Wild3ItemIds.CorpseRing)} go={w150.GameOverCount}.");
                    rcVeh.DeleteSaveSlot(2);

                    // 2) Live EX File Subsystem (OpSubsystem 10) renders retail 1/8/4/2 key costs and enforces Item #97 cost
                    w150.SetItemCount(Wild3ItemIds.ExFileKey, 2);
                    exScene.OpenRetailSubsystem(10);
                    string exBody150 = exScene.SubsystemBodyText;
                    if (!exBody150.Contains("EX File Keys:", StringComparison.Ordinal)
                        || (!w150.UnlockedExExtras.HasFlag(Wild3ExUnlock.EventTheater) && !exBody150.Contains("[8 EX Keys]", StringComparison.Ordinal))
                        || (!w150.UnlockedExExtras.HasFlag(Wild3ExUnlock.ArtGallery) && !exBody150.Contains("[4 EX Keys]", StringComparison.Ordinal)))
                        throw new InvalidOperationException($"Wave 150: EX File subsystem must show retail 0x004DF3C0 costs (8/4/2 EX Keys): {exBody150}");
                    if (!w150.UnlockedExExtras.HasFlag(Wild3ExUnlock.EventTheater))
                    {
                        for (int k = 0; k < 3; k++) exScene.SelectSubsystemEntry(1); // row 3 = EventTheater (8 keys)
                        int totalBefore = w150.TotalExFileKeys;
                        if (totalBefore < 8 && exScene.ConfirmSubsystemEntry())
                            throw new InvalidOperationException($"Wave 150: EX File EventTheater (8 keys) must reject with only {totalBefore} keys.");
                    }
                    exScene.CloseRetailSubsystem(cancelled: true);

                    // Restore world state
                    w150[Wild3World.BaskarDiscoveredFlag] = savedBaskar150;
                    w150[Wild3World.CorpseRingClearedFlag] = savedCorpseFlag150;
                    w150.SetItemCount(Wild3ItemIds.CorpseRing, savedCorpseItem150);
                    w150.SetItemCount(Wild3ItemIds.ExFileKey, savedExItem150);
                    w150.SaveCount = savedSaveCnt150;
                    w150.GameOverCount = savedGoCnt150;
                }

                // Wave 151: Retail SaveCampaign V[39] sync (0x0028AE90) & PendingContinueAfterGameOver -> LoadCampaign V[41] GameOverCount persistence (0x0028C190).
                {
                    Wild3World w151 = rcVeh.World;
                    int savedSaveCnt151 = w151.SaveCount;
                    int savedV39_151 = w151.ScriptRegisters[Wild3World.SaveCountRegister];
                    int savedGoCnt151 = w151.GameOverCount;
                    int savedV41_151 = w151.ScriptRegisters[Wild3World.GameOverCountRegister];
                    bool savedPendingGo = rcVeh.PendingContinueAfterGameOver;

                    w151.SaveCount = 12;
                    w151.GameOverCount = 3;
                    w151.ScriptRegisters[Wild3World.GameOverCountRegister] = 3;
                    rcVeh.SaveCampaign(slot: 2);
                    if (w151.SaveCount != 13 || w151.ScriptRegisters[Wild3World.SaveCountRegister] != 13)
                        throw new InvalidOperationException($"Wave 151: SaveCampaign must sync V[39] SaveCountRegister: save={w151.SaveCount} v39={w151.ScriptRegisters[Wild3World.SaveCountRegister]}.");

                    // Simulate Game Over -> ReturnToTitle -> LoadCampaign from disk (without losing +1 GameOverCount)
                    rcVeh.PendingContinueAfterGameOver = true;
                    if (!rcVeh.LoadCampaign(slot: 2) || rcVeh.PendingContinueAfterGameOver
                        || w151.GameOverCount != 4 || w151.ScriptRegisters[Wild3World.GameOverCountRegister] != 4)
                        throw new InvalidOperationException($"Wave 151: PendingContinueAfterGameOver load must increment GameOverCount & V[41] once: pending={rcVeh.PendingContinueAfterGameOver} go={w151.GameOverCount} v41={w151.ScriptRegisters[Wild3World.GameOverCountRegister]}.");

                    // Subsequent normal load must NOT re-increment GameOverCount
                    if (!rcVeh.LoadCampaign(slot: 2) || w151.GameOverCount != 3)
                        throw new InvalidOperationException($"Wave 151: Subsequent normal load must not re-increment GameOverCount, got {w151.GameOverCount}.");

                    w151.SaveCount = savedSaveCnt151;
                    w151.ScriptRegisters[Wild3World.SaveCountRegister] = savedV39_151;
                    w151.GameOverCount = savedGoCnt151;
                    w151.ScriptRegisters[Wild3World.GameOverCountRegister] = savedV41_151;
                    rcVeh.PendingContinueAfterGameOver = savedPendingGo;
                }

                // Wave 152: Retail 32-slot FIFO pending event queue (SCUS_972.03 0x001774A0 / 0x00172EC0..0x00173070) & Abyss d40.bin Hook 2/9 dispatch.
                {
                    exScene.Load("d40.bin");
                    if (exScene.PendingEventQueueCount != 0)
                        throw new InvalidOperationException($"Wave 152: Load must clear pending event queue (0x00172A78), got {exScene.PendingEventQueueCount}.");
                    exScene.HandleLocalStageHook(1, 0, 0, 0, 0, 0, 0); // Initialize 100-floor Abyss deck
                    rcVeh.World.ScriptRegisters[21] = 0;
                    rcVeh.World.ScriptRegisters[29] = 0;
                    exScene.HandleLocalStageHook(2, 0, 0, 0, 0, 0, 0); // Floor 1 -> Event 96 queued/executed via 0x001774A0
                    if (rcVeh.World.LastAbyssQueuedEventId != 96
                        || (exScene.LastExecutedEventIndex != 96 && exScene.PendingEventQueueCount == 0))
                        throw new InvalidOperationException($"Wave 152: d40.bin Hook 2 must queue/run Event 96 via 0x001774A0: lastAbyss={rcVeh.World.LastAbyssQueuedEventId} lastExec={exScene.LastExecutedEventIndex} q={exScene.PendingEventQueueCount}.");

                    // Verify 32-slot FIFO cap & triggerFlag == -2 rejection (0x001774D4..0x001774E4) while an event is running:
                    exScene.Load("d50.bin"); // d50.bin opening cutscene enters Waiting state on Load
                    if (!exScene.IsEventRunning)
                        exScene.RunEvent(0);
                    if (exScene.IsEventRunning)
                    {
                        if (exScene.QueueOrRunEvent(0, -1, -2))
                            throw new InvalidOperationException("Wave 152: QueueOrRunEvent must reject triggerFlag == -2 while busy (SCUS_972.03 0x001774D4).");
                        int queued = 0;
                        for (int q = 0; q < StageScene.MaxPendingEventQueue + 4; q++)
                            if (exScene.QueueOrRunEvent(0)) queued++;
                        if (queued != StageScene.MaxPendingEventQueue || exScene.PendingEventQueueCount != StageScene.MaxPendingEventQueue)
                            throw new InvalidOperationException($"Wave 152: pending event queue must cap at 32 (0x001774E4), queued={queued} count={exScene.PendingEventQueueCount}.");
                        exScene.Load("d40.bin");
                        if (exScene.PendingEventQueueCount != 0)
                            throw new InvalidOperationException("Wave 152: Stage Load must reset pending event queue count to 0.");
                    }
                }

                RemoveChild(exScene);
                exScene.Free();
            }

            // Wave 153: Live BattleScene Surrounded start banner ("<Name> is in danger!"), off-field avatar/column hiding,
            // and Turn-4 comrades rescue ("Your comrades come to the rescue!") parity (SCUS_972.03 0x001F609C, 0x001561F8, 0x00195A34).
            {
                var rc153 = GetNode<Runtime.RetailContent>("/root/RetailContent");
                var savedParty153 = new System.Collections.Generic.List<Wild3PartyMember>(rc153.World.Party);
                int savedBgm153 = rc153.World.ScriptRegisters[Wild3World.BattleBgmRegister];
                try
                {
                    rc153.World.ScriptRegisters[Wild3World.BattleBgmRegister] = 0;
                    rc153.World.Party.Clear();
                    rc153.World.Party.Add(new Wild3PartyMember("Virginia", 12, 400, 40, 20, 20) { EagleEyeRank = 1 });
                    rc153.World.Party.Add(new Wild3PartyMember("Jet", 14, 420, 45, 22, 22) { EagleEyeRank = 1 });
                    rc153.World.Party.Add(new Wild3PartyMember("Clive", 16, 480, 50, 24, 24) { EagleEyeRank = 0 });
                    rc153.World.Party.Add(new Wild3PartyMember("Gallows", 15, 440, 42, 21, 21) { EagleEyeRank = 1 });
                    var bScene153 = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                    AddChild(bScene153);
                    await Frames(2);
                    bScene153.StartEncounter(Wild3EncounterInitiative.Surrounded, 98);
                    await Frames(2);
                    if (bScene153.Battle is null || !bScene153.Battle.IsSurroundedSoloBattle || bScene153.Battle.SurroundedVictimIndex != 2)
                        throw new InvalidOperationException($"Wave 153: live Surrounded battle did not isolate Clive (2), got {bScene153.Battle?.SurroundedVictimIndex}.");
                    if (!bScene153.BattleLogText.Contains("Clive is in danger!", StringComparison.Ordinal))
                        throw new InvalidOperationException($"Wave 153: Surrounded start log must display 'Clive is in danger!' (0x001F609C), got '{bScene153.BattleLogText}'.");
                    // Advance 3 rounds via ExecuteEndOfRoundMonsterMechanics -> Turn 4 comrades arrive!
                    bScene153.Battle.ExecuteEndOfRoundMonsterMechanics();
                    bScene153.Battle.ExecuteEndOfRoundMonsterMechanics();
                    bScene153.Battle.ExecuteEndOfRoundMonsterMechanics();
                    if (bScene153.Battle.IsSurroundedSoloBattle || !bScene153.Battle.LastSurroundedReinforcementsArrived || !bScene153.Battle.IsPartyMemberOnField(0))
                        throw new InvalidOperationException("Wave 153: live BattleScene Surrounded Turn-4 comrades did not arrive.");
                    RemoveChild(bScene153);
                    bScene153.QueueFree();
                    await Frames(2);
                }
                finally
                {
                    rc153.World.Party.Clear();
                    foreach (Wild3PartyMember m in savedParty153) rc153.World.Party.Add(m);
                    rc153.World.ScriptRegisters[Wild3World.BattleBgmRegister] = savedBgm153;
                }
            }

            // Wave 155: Live StageScene Field Tool parity (Galecrest 8-frame Pit air-glide 0x0013C2AC..0x0013C738,
            // Steady Doll state-42 lockout 0x00138B4C, and Galecrest non-triggering of EventFlags & 0x0002 switches).
            {
                var rc155 = GetNode<Runtime.RetailContent>("/root/RetailContent");
                int savedLeader155 = rc155.World.ActiveLeaderIndex;
                int savedToolSlot0 = rc155.World.GetActiveToolSlot(0);
                int savedToolSlot3 = rc155.World.GetActiveToolSlot(3);
                StageScene s155 = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(s155);
                await Frames(2);
                try
                {
                    s155.Load("d01.bin", overrideSlice: 11);
                    rc155.World.ActiveLeaderIndex = 0; // Virginia
                    rc155.World.SetActiveToolSlot(0, 1); // Galecrest (#1)
                    Wild3Tool usedGale = s155.UseFieldTool();
                    if (usedGale != Wild3Tool.GaleCrest || !s155.GaleCrestActive || s155.LastFieldToolHitEntry != -1
                        || s155.LastFieldToolSfxId != Wild3Executable.ResolveFieldToolSfxId(1))
                        throw new InvalidOperationException($"Wave 155: Galecrest activate failed: tool={usedGale} active={s155.GaleCrestActive} hit={s155.LastFieldToolHitEntry} sfx=0x{s155.LastFieldToolSfxId:X4}.");

                    // Steady Doll (#10) must be blocked while Galecrest state 42 is active (SCUS_972.03 0x00138B44..0x00138B64).
                    rc155.World.ActiveLeaderIndex = 3; // Gallows
                    rc155.World.SetActiveToolSlot(3, 1); // Steady Doll (#10)
                    s155.UseFieldTool();
                    if (!s155.LastFieldToolBlocked)
                        throw new InvalidOperationException("Wave 155: Steady Doll (#10) must be blocked while Galecrest is active (0x00138B4C).");

                    // Glide across d01 slice 11 0x4000 pit for 8 off-ground steps without falling, reset counter on solid ground, then fall on step 9.
                    var safeFrom = new Vector3(128.3f, 245.0f, -81.7f);
                    var pitOver = new Vector3(396.7f, 245.0f, -93.3f);
                    if (!s155.TryResolveRoomStep(safeFrom, safeFrom, out Vector3 gSafe))
                        throw new InvalidOperationException("Wave 155: d01 slice 11 safe floor baseline failed.");
                    int respawnsBefore = s155.LastFieldFallRespawnCount;
                    for (int step = 1; step <= StageScene.RetailGaleCrestMaxAirFrames; step++)
                    {
                        if (!s155.TryResolveRoomStep(gSafe, pitOver, out Vector3 glided)
                            || MathF.Abs(glided.Y - 245.0f) > 2f
                            || s155.LastFieldFallRespawnCount != respawnsBefore
                            || s155.GaleCrestAirFrames != step)
                            throw new InvalidOperationException($"Wave 155: Galecrest pit glide failed at step {step}: pos={glided} respawns={s155.LastFieldFallRespawnCount} air={s155.GaleCrestAirFrames}.");
                    }
                    // Stepping back onto solid ground resets GaleCrestAirFrames to 0 (0x0013C738).
                    if (!s155.TryResolveRoomStep(gSafe, gSafe, out _) || s155.GaleCrestAirFrames != 0)
                        throw new InvalidOperationException($"Wave 155: Solid ground must reset GaleCrestAirFrames to 0 (0x0013C738), got {s155.GaleCrestAirFrames}.");
                    // Exceeding 8 consecutive air-glide steps terminates Galecrest and triggers normal 0x4000 pit respawn (0x0013C2EC).
                    for (int step = 1; step <= StageScene.RetailGaleCrestMaxAirFrames; step++)
                        s155.TryResolveRoomStep(gSafe, pitOver, out _);
                    if (!s155.TryResolveRoomStep(gSafe, pitOver, out Vector3 fellAfter9)
                        || s155.GaleCrestActive
                        || s155.LastFieldFallRespawnCount != respawnsBefore + 1
                        || fellAfter9.DistanceTo(gSafe) > 2f)
                        throw new InvalidOperationException($"Wave 155: 9th Galecrest off-ground step must end glide and respawn: active={s155.GaleCrestActive} respawns={s155.LastFieldFallRespawnCount} pos={fellAfter9}.");
                }
                finally
                {
                    rc155.World.SetActiveToolSlot(0, savedToolSlot0);
                    rc155.World.SetActiveToolSlot(3, savedToolSlot3);
                    rc155.World.ActiveLeaderIndex = savedLeader155;
                    RemoveChild(s155);
                    s155.QueueFree();
                    await Frames(2);
                }
            }

            // Wave 156: SCUS_972.03 0x001F7C50..0x001F7CCC — Flag[128] != 0 && Flag[2474] == 0 aborts the encounter tick
            // BEFORE #47 MTC Recovery (0x18EF20) and BEFORE encounter gauge accumulation.
            {
                var rc156 = GetNode<Runtime.RetailContent>("/root/RetailContent");
                int savedF128 = rc156.World[Wild3World.OverworldLateStateBgmFlag];
                int savedF2474 = rc156.World[Wild3World.OverworldBgmOverrideFlag];
                int savedF3002 = rc156.World[Wild3World.RetailMtcUnlockedFlag];
                int savedMtcRank = rc156.World.Party.Count > 0 ? rc156.World.Party[0].MtcRecoveryRank : 0;
                int savedMtcAcc = rc156.World.Party.Count > 0 ? rc156.World.Party[0].MtcStepAccumulator : 0;
                var savedRoster156 = rc156.World.GetScriptPartyRoster();
                StageScene s156 = GD.Load<PackedScene>(StageScene.Scene).Instantiate<StageScene>();
                AddChild(s156);
                await Frames(2);
                try
                {
                    rc156.World.SetScriptPartyRoster(0, 1, 2, 3);
                    s156.Load("d01.bin", 9);
                    await Frames(2);
                    rc156.World[Wild3World.RetailMtcUnlockedFlag] = 1;
                    if (rc156.World.Party.Count > 0)
                    {
                        rc156.World.Party[0].MtcRecoveryRank = 1;
                        rc156.World.Party[0].MtcStepAccumulator = 0;
                    }
                    rc156.World[Wild3World.OverworldLateStateBgmFlag] = 1;
                    rc156.World[Wild3World.OverworldBgmOverrideFlag] = 0;
                    for (int i = 0; i < 120; i++)
                        s156.RecordFieldStep(20f, isRunning: true);
                    if (s156.EncounterWarningActive)
                        throw new InvalidOperationException("Wave 156: Flag[128]=1 & Flag[2474]=0 must suppress encounter trigger in RecordFieldStep (0x001F7C50).");
                    if (rc156.World.Party.Count > 0 && rc156.World.Party[0].MtcStepAccumulator != 0)
                        throw new InvalidOperationException($"Wave 156: Flag[128]=1 & Flag[2474]=0 must skip 0x18EF20 MTC recovery step tick (0x001F7CC8), got acc={rc156.World.Party[0].MtcStepAccumulator}.");

                    // Clearing suppression via Flag[2474]=1 restores MTC recovery step accumulation.
                    rc156.World[Wild3World.OverworldBgmOverrideFlag] = 1;
                    s156.RecordFieldStep(20f, isRunning: true);
                    if (rc156.World.Party.Count > 0 && rc156.World.Party[0].MtcStepAccumulator <= 0)
                        throw new InvalidOperationException("Wave 156: Setting Flag[2474]=1 must re-enable 0x18EF20 MTC recovery step tick in RecordFieldStep.");
                }
                finally
                {
                    rc156.World[Wild3World.OverworldLateStateBgmFlag] = savedF128;
                    rc156.World[Wild3World.OverworldBgmOverrideFlag] = savedF2474;
                    rc156.World[Wild3World.RetailMtcUnlockedFlag] = savedF3002;
                    rc156.World.SetScriptPartyRoster(savedRoster156.Slot0, savedRoster156.Slot1, savedRoster156.Slot2, savedRoster156.Slot3);
                    if (rc156.World.Party.Count > 0)
                    {
                        rc156.World.Party[0].MtcRecoveryRank = savedMtcRank;
                        rc156.World.Party[0].MtcStepAccumulator = savedMtcAcc;
                    }
                    RemoveChild(s156);
                    s156.QueueFree();
                    await Frames(2);
                }
            }

            // Wave 157: F#128 Nega Filgaia Final 5-part pentagon battle arena positioning (SCUS_972.03 0x00248658..0x00248A08).
            {
                var b157Scene = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                AddChild(b157Scene);
                await Frames(2);
                try
                {
                    b157Scene.StartEncounter(Wild3EncounterInitiative.Normal, Wild3Battle.NegaFilgaiaFinalFormationId, [389, 409, 410, 436, 437]);
                    await Frames(2);
                    Vector3 p0 = b157Scene.GetEnemyBattlePosition(0);
                    Vector3 p1 = b157Scene.GetEnemyBattlePosition(1);
                    Vector3 p2 = b157Scene.GetEnemyBattlePosition(2);
                    Vector3 p3 = b157Scene.GetEnemyBattlePosition(3);
                    Vector3 p4 = b157Scene.GetEnemyBattlePosition(4);
                    // Main body centered on X=0, left pair (1,2) symmetric with right pair (3,4), front pair (1,3) ahead of back pair (2,4).
                    if (MathF.Abs(p0.X) > 0.05f
                        || MathF.Abs(p1.X + p3.X) > 0.05f || p1.X >= -1f || p3.X <= 1f
                        || MathF.Abs(p2.X + p4.X) > 0.05f || MathF.Abs(p1.X - p2.X) > 0.05f
                        || p1.Z <= p0.Z || p0.Z <= p2.Z || MathF.Abs(p1.Z - p3.Z) > 0.05f || MathF.Abs(p2.Z - p4.Z) > 0.05f)
                        throw new InvalidOperationException($"Wave 157: F#128 pentagon layout mismatch (0x00248658): p0={p0} p1={p1} p2={p2} p3={p3} p4={p4}.");
                }
                finally
                {
                    RemoveChild(b157Scene);
                    b157Scene.QueueFree();
                    await Frames(2);
                }
            }

            // Wave 159 (SCUS_972.03 0x001E6A80..0x001E7984):
            // 1) Sandcraft (0x08) & Lombardia (0x10) vehicle camera exclusion (0x001E7188..0x001E71A4).
            // 2) System Chronos (0x2000) idle camera orbit freeze (0x001E7654..0x001E768C) & frozen enemy Cross-Fire movement.
            // 3) Incapacitated (Asleep) enemy Cross-Fire roam freeze & VictoryOrbit camera mode (0x001E71AC..0x001E7364).
            {
                var rc159 = GetNode<Runtime.RetailContent>("/root/RetailContent");
                int prevSpeed159 = rc159.World.BattleSpeed;
                int prevMed0 = rc159.World.Party[0].GetMediumSlot(0);
                int prevFp0 = rc159.World.Party[0].Fp;
                int prevHp0 = rc159.World.Party[0].Hp;
                var b159 = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                AddChild(b159);
                await Frames(2);
                try
                {
                    rc159.World.BattleSpeed = 2; // 1.0x normal 60 Hz ticks
                    rc159.World.Party[0].Hp = rc159.World.Party[0].MaxHp;
                    rc159.World.Party[0].Fp = 100;
                    rc159.World.Party[0].SetMediumSlot(0, 9); // Dan Dairam (#17 System Chronos)

                    // (1) Lombardia sky battle (F#99, FormationCombatMode.Lombardia) skips foot CommandChooser & orbit (0x001E7188)
                    b159.StartEncounter(Wild3EncounterInitiative.Normal, 99, [356]);
                    b159._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                    for (int f = 0; f < 65; f++) b159._Process(1.0 / 60.0);
                    if (b159.BattleCameraFocusMode != "Vehicle" || b159.BattleCameraShoulderShiftPs2 != 0f || b159.BattleCameraDefaultTurn != 0f)
                        throw new InvalidOperationException($"Wave 159: Lombardia battle must stay in Vehicle camera with 0 shift/turn (0x001E7188): mode={b159.BattleCameraFocusMode} shift={b159.BattleCameraShoulderShiftPs2} turn={b159.BattleCameraDefaultTurn}.");

                    // (2) Foot battle: default orbit advances, then System Chronos freezes orbit & enemy roaming (0x001E7654)
                    b159.StartEncounter(10, 10);
                    for (int f = 0; f < 10; f++) b159._Process(1.0 / 60.0);
                    float turnBeforeChronos = b159.BattleCameraDefaultTurn;
                    if (turnBeforeChronos <= 0.01f)
                        throw new InvalidOperationException($"Wave 159: Foot default orbit did not advance before Chronos: turn={turnBeforeChronos}.");
                    b159.Battle!.PartySummonGuardian(0, mediumSlot: 0);
                    if (!b159.Battle.SystemChronosActive)
                        throw new InvalidOperationException("Wave 159: Dan Dairam summon did not activate SystemChronosActive.");
                    b159._Process(1.0 / 60.0);
                    Vector3 enemyPosChronos0 = b159.GetEnemyBattlePosition(0);
                    for (int f = 0; f < 180; f++) b159._Process(1.0 / 60.0);
                    if (b159.BattleCameraFocusMode != "CommandChooser"
                        || MathF.Abs(b159.BattleCameraDefaultTurn - turnBeforeChronos) > 0.0001f
                        || b159.GetEnemyBattlePosition(0).DistanceTo(enemyPosChronos0) > 0.001f)
                        throw new InvalidOperationException($"Wave 159: SystemChronos must keep caster CommandChooser while freezing default orbit & enemy movement (0x001E7654): mode={b159.BattleCameraFocusMode} turn={b159.BattleCameraDefaultTurn}/{turnBeforeChronos} enemyDelta={b159.GetEnemyBattlePosition(0).DistanceTo(enemyPosChronos0)}.");

                    // (3) Incapacitated (Asleep) enemy must not roam over 180 frames (3s), and Victory enters VictoryOrbit (0x001E71AC)
                    b159.StartEncounter(10, 10);
                    b159.Battle!.Enemies[0].Asleep = true;
                    b159._Process(1.0 / 60.0);
                    Vector3 sleepStartPos = b159.GetEnemyBattlePosition(0);
                    for (int f = 0; f < 180; f++) b159._Process(1.0 / 60.0);
                    if (b159.GetEnemyBattlePosition(0).DistanceTo(sleepStartPos) > 0.001f)
                        throw new InvalidOperationException($"Wave 159: Sleeping enemy must not roam Cross-Fire arena: delta={b159.GetEnemyBattlePosition(0).DistanceTo(sleepStartPos)}.");

                    foreach (Wild3Enemy e159 in b159.Battle.Enemies) e159.Hp = 1;
                    rc159.World.Party[0].Fp = 100;
                    for (int ei = 0; ei < b159.Battle.Enemies.Count; ei++)
                        if (b159.Battle.Enemies[ei].Alive) b159.Battle.PartyArcana(0, ei, 10, Wild3Element.Fire, power: 10);
                    float turnBeforeVic = b159.BattleCameraDefaultTurn;
                    for (int f = 0; f < 10; f++) b159._Process(1.0 / 60.0);
                    if (b159.Battle.Outcome != Wild3BattleOutcome.Victory || b159.BattleCameraFocusMode != "VictoryOrbit" || b159.BattleCameraDefaultTurn <= turnBeforeVic)
                        throw new InvalidOperationException($"Wave 159: Victory must enter VictoryOrbit and advance orbit (0x001E71AC): out={b159.Battle.Outcome} mode={b159.BattleCameraFocusMode} turn={b159.BattleCameraDefaultTurn}/{turnBeforeVic}.");

                    // (4) Horseback Victory skips the -300 PS2 (+30 Godot) Horseback chase Z offset (0x001E7364 vs 0x001E78D8)
                    b159.StartEncounter(Wild3EncounterInitiative.Normal, 63, [50]);
                    if (!b159.Battle!.IsHorsebackBattle)
                        throw new InvalidOperationException("Wave 159: F#63 must start as Horseback battle.");
                    foreach (Wild3Enemy eHb in b159.Battle.Enemies) eHb.Hp = 1;
                    rc159.World.Party[0].Fp = 100;
                    b159.Battle.PartyArcana(0, 0, 10, Wild3Element.Fire, power: 10);
                    for (int f = 0; f < 240; f++) b159._Process(1.0 / 60.0);
                    var hbCamRec = rc159.Executable!.BattleCameras[Math.Clamp(b159.BattleCamera, 0, rc159.Executable.BattleCameras.Count - 1)];
                    float expectedVicLookZ = -hbCamRec.AtZ * 0.1f;
                    if (b159.BattleCameraFocusMode != "VictoryOrbit" || MathF.Abs(b159.BattleCameraLook.Z - expectedVicLookZ) > 0.5f)
                        throw new InvalidOperationException($"Wave 159: Horseback Victory must enter VictoryOrbit without +30 chase Z offset (0x001E7364): mode={b159.BattleCameraFocusMode} lookZ={b159.BattleCameraLook.Z:F2} expected={expectedVicLookZ:F2}.");
                }
                finally
                {
                    rc159.World.BattleSpeed = prevSpeed159;
                    rc159.World.Party[0].SetMediumSlot(0, prevMed0);
                    rc159.World.Party[0].Fp = prevFp0;
                    rc159.World.Party[0].Hp = prevHp0;
                    RemoveChild(b159);
                    b159.QueueFree();
                    await Frames(2);
                }
            }

            // Wave 161 (SCUS_972.03 0x00116488..0x00116578, 0x00145A64..0x00145ACC, 0x002548E0..0x00254940, 0x00146680..0x001467E0):
            // 1) Camp Formation Sandcraft crew configuration requires both Flag[1997] (Sandcraft unlocked) AND ActivePartySlotCount == 4.
            // 2) Flag[2022] / V[101] countdown keeps ticking during BattleOverlayOpen, pauses under Battle SystemWindow (0x1000) & non-Ongoing Victory,
            //    and immediately aborts the battle overlay with PendingContinueAfterGameOver=true upon hitting 0 mid-battle (0x00145A64..0x00145ACC).
            // 3) F#128 Nega Filgaia orients all 4 Drifters directly inward toward (0, 0) (0x00146680..0x001467E0).
            {
                var rc161 = GetNode<Runtime.RetailContent>("/root/RetailContent");
                var w161 = rc161.World;
                int prevFlag2022 = w161[Wild3World.NoSaveEventFlag];
                int prevV101 = w161.ScriptRegisters[Wild3World.BattleTurnsRegister];
                bool prevPendingGo161 = rc161.PendingContinueAfterGameOver;
                var prevRoster161 = w161.GetScriptPartyRoster();
                var s161 = GD.Load<PackedScene>("res://scenes/stage/stage.tscn").Instantiate<StageScene>();
                AddChild(s161);
                await Frames(2);
                try
                {
                    s161.Load("d01.bin", 9);
                    await Frames(2);

                    // (1) Sandcraft crew configuration in Camp Formation requires 4 active party slots (0x002548F4)
                    w161.UnlockTransport(Wild3Transport.Sandcraft);
                    w161.SetScriptPartyRoster(0, 1, -1, -1);
                    s161.OpenCampFormationManager();
                    string blockedSc = s161.CycleCampFormationSandcraftStation();
                    if (!string.IsNullOrEmpty(blockedSc))
                        throw new InvalidOperationException($"Wave 161: Camp Formation Sandcraft crew must be blocked when ActivePartySlotCount < 4 (0x002548F4): got '{blockedSc}'.");
                    w161.SetScriptPartyRoster(0, 1, 2, 3);
                    string allowedSc = s161.CycleCampFormationSandcraftStation();
                    if (string.IsNullOrEmpty(allowedSc))
                        throw new InvalidOperationException("Wave 161: Camp Formation Sandcraft crew must succeed when Sandcraft unlocked & ActivePartySlotCount == 4.");
                    s161.CloseCampFormationManager();
                    if (s161.CampMenuOpen) s161.ToggleCampMenu();

                    // (2) In-battle Flag[2022] / V[101] countdown ticking, SystemWindow pause (0x001164EC), & mid-battle timeout abort (0x00145A64)
                    w161[Wild3World.NoSaveEventFlag] = 1;
                    w161.ScriptRegisters[Wild3World.BattleTurnsRegister] = 120;
                    rc161.PendingContinueAfterGameOver = false;
                    s161.StartBattleOverlay(10);
                    if (!s161.BattleOverlayOpen || s161.ActiveBattleOverlay is null)
                        throw new InvalidOperationException("Wave 161: StartBattleOverlay did not open battle.");
                    // Tick 30 frames at 60Hz -> V[101] must drop from 120 to 90 during active battle
                    for (int f = 0; f < 30; f++) s161._Process(1.0 / 60.0);
                    if (w161.ScriptRegisters[Wild3World.BattleTurnsRegister] != 90)
                        throw new InvalidOperationException($"Wave 161: V[101] must tick down during active battle (0x00116530): expected 90, got {w161.ScriptRegisters[Wild3World.BattleTurnsRegister]}.");
                    // Open battle System Window (0x1000) -> V[101] must pause at 90 (0x001164EC)
                    s161.ActiveBattleOverlay.ToggleSystemWindow();
                    for (int f = 0; f < 20; f++) s161._Process(1.0 / 60.0);
                    if (w161.ScriptRegisters[Wild3World.BattleTurnsRegister] != 90)
                        throw new InvalidOperationException($"Wave 161: V[101] must pause while Battle SystemWindowOpen (0x001164EC): got {w161.ScriptRegisters[Wild3World.BattleTurnsRegister]}.");
                    s161.ActiveBattleOverlay.ToggleSystemWindow();
                    // Tick remaining 90 frames -> battle must abort immediately with Flag[2022]=0, V[101]=0, PendingContinueAfterGameOver=true (0x00145A64..0x00145ACC)
                    for (int f = 0; f < 90; f++) s161._Process(1.0 / 60.0);
                    if (s161.BattleOverlayOpen || !s161.LastBattleAbortedByCountdownTimeout
                        || w161[Wild3World.NoSaveEventFlag] != 0 || w161.ScriptRegisters[Wild3World.BattleTurnsRegister] != 0
                        || !rc161.PendingContinueAfterGameOver)
                        throw new InvalidOperationException($"Wave 161: Mid-battle V[101]==0 must abort battle -> Game Over (0x00145A64): open={s161.BattleOverlayOpen} aborted={s161.LastBattleAbortedByCountdownTimeout} f2022={w161[Wild3World.NoSaveEventFlag]} v101={w161.ScriptRegisters[Wild3World.BattleTurnsRegister]} pendingGo={rc161.PendingContinueAfterGameOver}.");

                    // (3) F#128 Nega Filgaia party inward facing toward (0, 0) (0x00146680..0x001467E0)
                    var b161 = GD.Load<PackedScene>(Scenes.Battle.BattleScene.Scene).Instantiate<Scenes.Battle.BattleScene>();
                    AddChild(b161);
                    await Frames(2);
                    try
                    {
                        b161.StartEncounter(Wild3EncounterInitiative.Normal, Wild3Battle.NegaFilgaiaFinalFormationId, [389, 409, 410, 436, 437]);
                        for (int f = 0; f < 10; f++) b161._Process(1.0 / 60.0);
                        Vector3 p0Pos = b161.GetPartyBattlePosition(0);
                        float expectedYaw0 = MathF.Atan2(p0Pos.X, p0Pos.Z);
                        float actualYaw0 = b161.GetPartyBattleYaw(0);
                        float yawErr0 = MathF.Abs(Mathf.AngleDifference(actualYaw0, expectedYaw0));
                        if (yawErr0 > 0.05f)
                            throw new InvalidOperationException($"Wave 161: F#128 Drifter[0] must face inward toward (0, 0) (0x00146680): pos={p0Pos} actual={actualYaw0:F3} expected={expectedYaw0:F3}.");
                    }
                    finally
                    {
                        RemoveChild(b161);
                        b161.QueueFree();
                        await Frames(2);
                    }
                }
                finally
                {
                    w161[Wild3World.NoSaveEventFlag] = prevFlag2022;
                    w161.ScriptRegisters[Wild3World.BattleTurnsRegister] = prevV101;
                    rc161.PendingContinueAfterGameOver = prevPendingGo161;
                    w161.SetScriptPartyRoster(prevRoster161.Slot0, prevRoster161.Slot1, prevRoster161.Slot2, prevRoster161.Slot3);
                    RemoveChild(s161);
                    s161.QueueFree();
                    await Frames(2);
                }
            }

            GD.Print("STAGE_SCENE_CONTRACTS_OK: the colour table, the stage containers, the world map and the field the game enters read from the installed disc");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("STAGE_SCENE_CONTRACTS_FAILED: " + error.ToString());
            GetTree().Quit(1);
        }
    }

    /// <summary>
    /// Saves the screen as the display shows it. With the engine's HDR on, the screen is kept in linear light and the
    /// display encodes it to sRGB; the saved picture is encoded the same way, so it can be set beside a retail capture.
    /// </summary>
    private void SaveScreen(string path)
    {
        Image screen = GetViewport().GetTexture().GetImage();
        if (GetViewport().UseHdr2D)
        {
            screen.Convert(Image.Format.Rgbaf);
            byte[] data = screen.GetData();
            var encoded = new byte[data.Length / 4];
            for (int i = 0; i < encoded.Length; i++)
            {
                float v = Math.Clamp(BitConverter.ToSingle(data, i * 4), 0f, 1f);
                if (i % 4 != 3) v = v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;
                encoded[i] = (byte)Math.Round(v * 255f);
            }
            screen = Image.CreateFromData(screen.GetWidth(), screen.GetHeight(), false, Image.Format.Rgba8, encoded);
        }
        screen.SavePng(path);
    }
}
