// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Scenes.Title;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the title screen of the installed disc: the startup logo the executable defines, the wording of the menu,
/// and that the screen moves its selection and opens the settings window. Arguments: <c>--install-root=DIR</c> and
/// optionally <c>--capture=DIR</c> (on a display) to save a picture of the screen.
/// </summary>
public partial class TitleContracts : Node
{
    private string _capture = "";

    /// <summary>Waits for the given number of frames.</summary>
    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int frame = 0; frame < count; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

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

            byte[] bytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3Executable.File));
            var executable = new Wild3Executable(bytes);

            // The startup logo's definition, read from the installed executable.
            var logo = executable.BootLogo;
            if (logo.Lines.Count != 2) throw new InvalidOperationException("The startup logo does not hold two lines of title.");
            if (logo.Lines[0] != "WILDARMS") throw new InvalidOperationException($"The first line of the title is {logo.Lines[0]}.");
            if (logo.Lines[1] != "Advanced3rd") throw new InvalidOperationException($"The second line of the title is {logo.Lines[1]}.");
            if (logo.BackgroundAlpha != 64) throw new InvalidOperationException($"The background's alpha is {logo.BackgroundAlpha}, not 64.");
            if (logo.BackgroundColours.Count != BootLogo.BackgroundCount) throw new InvalidOperationException("The startup logo does not hold four background colours.");
            if (logo.BackgroundColours[0] != new TitleColour(128, 13, 0)) throw new InvalidOperationException("The first background colour is not the disc's.");
            if (logo.BackgroundColours[3] != new TitleColour(128, 87, 15)) throw new InvalidOperationException("The last background colour is not the disc's.");
            if (logo.LightDirections.Count != BootLogo.LightCount) throw new InvalidOperationException("The startup logo does not hold three lights.");
            if (logo.LightColours.Count != BootLogo.LightCount) throw new InvalidOperationException("The startup logo does not hold three light colours.");
            if (logo.Ambient != new TitleColour(31, 31, 31)) throw new InvalidOperationException("The ambient light is not the disc's.");

            // The table of the game's own words, and the menu taken from it.
            if (executable.Words.Count != Wild3Executable.WordCount) throw new InvalidOperationException("The table of words is not the size the retail disc has.");
            foreach (string word in new[] { "Load", "New Game", "Setting", "No Wild Arms 3 save data detected." })
                if (executable.Words.IndexOf(word) < 0) throw new InvalidOperationException($"The executable does not hold the wording \"{word}\".");
            var title = Wild3Title.Read(executable);
            if (title.Items.Count != 3) throw new InvalidOperationException($"The Load window holds {title.Items.Count} choices, not 3.");
            if (title.Items[0].Label != "Load" || title.Items[1].Label != "New Game")
                throw new InvalidOperationException("The Load window does not begin with Load and New Game, as retail does.");

            // The screen itself: the menu shows the disc's words, the selection moves, and Setting opens the window.
            var screen = GD.Load<PackedScene>("res://scenes/title/title.tscn").Instantiate<TitleSequence>();
            AddChild(screen);
            await Frames(2);
            var labels = new List<string>(screen.Labels);
            if (labels.Count != 3) throw new InvalidOperationException($"The screen shows {labels.Count} choices, not 3.");
            if (labels[0] != "Load" || labels[2] != "Setting") throw new InvalidOperationException("The screen does not show the disc's wording.");
            if (screen.FindChild("RetailLoadTab", true, false) is not TextureRect { Texture: ImageTexture loadTabTex } || loadTabTex.GetWidth() != Wild3SysArchive.WindowTabRect.Width)
                throw new InvalidOperationException("Load window tab is not assembled from SYS/SYS.BIN block 2 WindowTabRect.");
            if (screen.FindChild("RetailSaveOverlayTab", true, false) is not TextureRect { Texture: ImageTexture saveTabTex } || saveTabTex.GetWidth() != Wild3SysArchive.WindowTabRect.Width
                || screen.FindChild("RetailSaveButtonStrip", true, false) is not HBoxContainer { } saveStrip || saveStrip.GetChildCount() < 4)
                throw new InvalidOperationException("Title Save/SoundTest/Prologue overlay is missing retail SYS[2] WindowTabRect tab or 0x00331D90 DualShock 2 button strip.");
            if (screen.Selected != 0) throw new InvalidOperationException("The selection does not begin on the first item.");
            // As on the console, the title shows only its logo until Start; up and down do nothing yet.
            if (!screen.AwaitingStart) throw new InvalidOperationException("The title does not wait for Start.");
            if (screen.ShowingBootCards) throw new InvalidOperationException("The title shows the boot's cards without a boot.");
            // the logo settles, and "PUSH START button" blinks 30 frames on and 30 off
            await Frames(TitleSequence.IntroFrames + 2);
            bool litFirst = screen.PushStartLit;
            await Frames(TitleSequence.BlinkFrames);
            if (screen.PushStartLit == litFirst) throw new InvalidOperationException("PUSH START button does not blink.");
            await Frames(TitleSequence.BlinkFrames);
            if (screen.PushStartLit != litFirst) throw new InvalidOperationException("PUSH START button does not blink every 30 frames.");
            if (_capture.Length != 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Directory.CreateDirectory(_capture);
                SaveScreen(Path.Combine(_capture, "title.png"));
            }
            screen._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            await Frames(2);
            if (screen.Selected != 0 || !screen.AwaitingStart) throw new InvalidOperationException("Down moves the menu before Start.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_start", Pressed = true });
            await Frames(2);
            if (screen.AwaitingStart || !screen.LeavingLogo) throw new InvalidOperationException("Start does not begin the logo's fade.");
            await Frames(TitleSequence.LogoFadeFrames + TitleSequence.MenuDelayFrames + 2);
            if (screen.LeavingLogo) throw new InvalidOperationException("The menu window does not follow the logo's fade.");
            if (_capture.Length != 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveScreen(Path.Combine(_capture, "title_menu.png"));
                screen.OpenSaveManager();
                await Frames(2);
                if (!screen.SaveManagerOpen) throw new InvalidOperationException("TitleSequence.OpenSaveManager did not open Save Data Management overlay.");
                SaveScreen(Path.Combine(_capture, "save_manager.png"));
                screen.CloseSaveManager();
                await Frames(2);
                screen._UnhandledInput(new InputEventAction { Action = "ps_select", Pressed = true });
                await Frames(2);
                if (!screen.SoundTestOpen) throw new InvalidOperationException("ps_select did not open EX File Sound Test.");
                screen._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
                screen._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
                await Frames(2);
                SaveScreen(Path.Combine(_capture, "sound_test.png"));
                screen._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
                await Frames(2);
                if (screen.SoundTestOpen) throw new InvalidOperationException("ps_cross did not close EX File Sound Test.");
            }
            // The Load window, as the longplay shows it: it opens on SLOT 1's file 01; the arrows walk the two cards'
            // 15 files each, Triangle opens copy and delete, Up from SLOT 1 goes to the choices and hides the files,
            // and New Game asks "Start a new game?" with the cursor on NO.
            if (!screen.ChoosingFile || screen.SelectedSaveSlot != 0 || screen.Selected != 0)
                throw new InvalidOperationException("The Load window does not open on SLOT 1's file 01.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
            await Frames(1);
            screen._UnhandledInput(new InputEventAction { Action = "ps_down", Pressed = true });
            await Frames(1);
            if (screen.SelectedSaveSlot != Runtime.RetailContent.SaveFilesPerCard + 1)
                throw new InvalidOperationException($"Right then Down lands on file {screen.SelectedSaveSlot}, not SLOT 2's file 02.");
            if (_capture.Length != 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveScreen(Path.Combine(_capture, "load_files.png"));
            }
            screen._UnhandledInput(new InputEventAction { Action = "ps_triangle", Pressed = true });
            await Frames(2);
            if (!screen.SaveManagerOpen) throw new InvalidOperationException("Triangle on a file does not open copy and delete.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
            await Frames(1);
            if (screen.SaveManagerOpen) throw new InvalidOperationException("Cross did not close SaveManager.");
            for (int move = 0; move < 2; move++)
            {
                screen._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });
                await Frames(1);
            }
            if (screen.ChoosingFile) throw new InvalidOperationException("Up from SLOT 1 does not go back to the choices.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
            await Frames(1);
            screen._UnhandledInput(new InputEventAction { Action = "ps_circle", Pressed = true });
            await Frames(2);
            if (!screen.AskingNewGame || screen.AnswerYes) throw new InvalidOperationException("New Game does not ask first, with the cursor on NO.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_up", Pressed = true });
            await Frames(1);
            if (!screen.AnswerYes) throw new InvalidOperationException("Up does not move the answer to YES.");
            if (_capture.Length != 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveScreen(Path.Combine(_capture, "new_game_question.png"));
            }
            screen._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
            await Frames(1);
            if (screen.AskingNewGame) throw new InvalidOperationException("Cross does not close the question.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
            await Frames(1);
            if (screen.Selected != 2) throw new InvalidOperationException("The selection does not reach the Setting tab.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_start", Pressed = true });
            await Frames(2);
            if (!screen.Settings.Visible) throw new InvalidOperationException("The Settings item does not open the settings window.");

            if (_capture.Length != 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                SaveScreen(Path.Combine(_capture, "settings.png"));
            }
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-settings-audio=", StringComparison.Ordinal))
                {
                    string saPath = arg["--capture-settings-audio=".Length..];
                    screen.Settings.SelectTab(2);
                    await Frames(2);
                    Directory.CreateDirectory(Path.GetDirectoryName(saPath) ?? ".");
                    SaveScreen(saPath);
                    screen.Settings.SelectTab(0);
                }
            }

            // Retail font (24x24 & 16x16 glyphs + proportional kerning metrics) and BGM archive (126 tracks).
            var content = GetNode<Runtime.RetailContent>("/root/RetailContent");
            var retailFont = content.RetailFont ?? throw new InvalidOperationException("RetailFont did not load from SCUS_972.03.");
            {
                // the Load window's bold face: block 1 of SYS/SYS.BIN, a 512-wide sheet whose 12 by 16 cells hold A-Z and 0-9
                var sys = content.SysArchive ?? throw new InvalidOperationException("SYS/SYS.BIN did not load.");
                byte[] bold = sys.BoldFaceCoverage();
                int Ink(char ch)
                {
                    int cell = Wild3SysArchive.BoldFaceCharacters.IndexOf(ch) * Wild3SysArchive.BoldFaceCell, sum = 0;
                    for (int y = 0; y < Wild3SysArchive.BoldFaceHeight; y++)
                        for (int x = 0; x < Wild3SysArchive.BoldFaceCell; x++)
                            if (bold[y * Wild3SysArchive.BoldFaceSheetWidth + cell + x] > 128) sum++;
                    return sum;
                }
                foreach (char ch in "SLOT0123456789/")
                    if (Ink(ch) < 10) throw new InvalidOperationException($"The bold face's '{ch}' cell holds no glyph.");
            }
            int slotA = retailFont.SlotOf('A');
            int slotI = retailFont.SlotOf('I');
            int slotW = retailFont.SlotOf('W');
            if (slotA != 118 || slotI != 126 || slotW != 140)
                throw new InvalidOperationException($"Unexpected retail font slots: A={slotA}, I={slotI}, W={slotW}.");
            // each face has its own table from 0x2B35D0 (0x2A6 bytes apiece): the main face's A, I and W advance 19, 5
            // and 23; the next face's 18, 6 and 20
            if (retailFont.MetricsOf(slotA).Advance != 19 || retailFont.MetricsOf(slotI).Advance != 5 || retailFont.MetricsOf(slotW).Advance != 23)
                throw new InvalidOperationException("Retail font kerning metrics do not match SCUS_972.03's main face.");
            if (retailFont.MetricsOf(slotA, Wild3FontFace.Alt24).Advance != 18 || retailFont.MetricsOf(slotI, Wild3FontFace.Alt24).Advance != 6 || retailFont.MetricsOf(slotW, Wild3FontFace.Alt24).Advance != 20)
                throw new InvalidOperationException("Retail font kerning metrics do not match SCUS_972.03's second face.");
            // the layout advances each glyph by its metric less one and the space by 7, which sets the longplay's
            // "I'm all right." 123 pixels wide
            if (retailFont.MeasureStringWidth("I'm all right.") != 117f)
                throw new InvalidOperationException($"\"I'm all right.\" advances {retailFont.MeasureStringWidth("I'm all right.")}, not retail's 117.");
            byte[] glyphA = retailFont.DecodeGlyphRgba(Wild3FontFace.Main24, slotA);
            int litA = 0;
            for (int i = 3; i < glyphA.Length; i += 4) if (glyphA[i] > 0) litA++;
            if (litA < 80) throw new InvalidOperationException($"Retail font glyph A decoded only {litA} lit pixels.");

            var bgm = content.Bgm ?? throw new InvalidOperationException("Wild3BgmArchive did not load from BGM/WA3BGM.DAT.");
            if (bgm.Tracks.Count != Wild3BgmArchive.TrackCount)
                throw new InvalidOperationException($"Wild3BgmArchive read {bgm.Tracks.Count} tracks, not {Wild3BgmArchive.TrackCount}.");
            using (FileStream bgmStream = File.OpenRead(content.BgmPath))
            {
                byte[] pcm = bgm.DecodeTrackPcm16(bgmStream, 1, maxSeconds: 1);
                if (pcm.Length < 48000 * 4) throw new InvalidOperationException("BGM track 1 decoded fewer than 1 second of stereo PCM.");
                bool anySignal = false;
                for (int i = 0; i < pcm.Length; i++) if (pcm[i] != 0) { anySignal = true; break; }
                if (!anySignal) throw new InvalidOperationException("BGM track 1 decoded pure silence.");
            }
            // Retail EX File Music Box table (SCUS_972.03 0x002F10D0 / 0x002E6894): 60 tracks starting with Track 7 ("TITLE").
            if (bgm.MusicBoxEntries.Count != 60)
                throw new InvalidOperationException($"Wild3BgmArchive MusicBoxEntries read {bgm.MusicBoxEntries.Count}, expected 60.");
            if (bgm.MusicBoxEntries[0].TrackId != Wild3BgmArchive.TitleTrack || bgm.MusicBoxEntries[0].RetailLabel != "TITLE")
                throw new InvalidOperationException($"MusicBox[0] was ({bgm.MusicBoxEntries[0].TrackId}, '{bgm.MusicBoxEntries[0].RetailLabel}'), expected (7, 'TITLE').");
            if (bgm.MusicBoxLabel(Wild3BgmArchive.OverworldFootTrack) != "FIELD_01"
                || bgm.MusicBoxLabel(Wild3BgmArchive.OverworldHorseTrack) != "FIELD_01"
                || bgm.MusicBoxLabel(Wild3BgmArchive.OverworldSandcraftTrack) != "FIELD_02"
                || bgm.MusicBoxLabel(Wild3BgmArchive.OverworldLombardiaTrack) != "FIELD_03"
                || bgm.MusicBoxLabel(Wild3BgmArchive.NormalBattleTrack) != "BATTLE_01"
                || bgm.MusicBoxLabel(Wild3BgmArchive.AmbushBattleTrack) != "BATTLE_02"
                || bgm.MusicBoxLabel(Wild3BgmArchive.BossBattleTrack) != "BATTLE_03"
                || bgm.MusicBoxLabel(Wild3BgmArchive.SandcraftBattleTrack) != "BATTLE_07"
                || bgm.MusicBoxLabel(Wild3BgmArchive.LombardiaBattleTrack) != "BATTLE_08"
                || bgm.MusicBoxLabel(Wild3BgmArchive.VictoryTrack) != "BATTLE_10"
                || bgm.MusicBoxLabel(Wild3BgmArchive.DefeatTrack) != "BATTLE_11")
                throw new InvalidOperationException("MusicBoxLabel did not match SCUS_972.03 0x002F10D0/0x002E6894 retail BGM mapping.");
            using (FileStream titleBgmStream = File.OpenRead(content.BgmPath))
            {
                byte[] titlePcm = bgm.DecodeTrackPcm16(titleBgmStream, Wild3BgmArchive.TitleTrack, maxSeconds: 1);
                if (titlePcm.Length < 48000 * 4)
                    throw new InvalidOperationException($"Retail Title BGM track {Wild3BgmArchive.TitleTrack} decoded fewer than 1s of stereo PCM.");
            }
            if (!content.World.IsMusicBoxTrackUnlocked(Wild3BgmArchive.TitleTrack))
                throw new InvalidOperationException($"TitleSequence did not unlock Music Box Flag[{Wild3World.MusicBoxUnlockFlagBase + Wild3BgmArchive.TitleTrack}] for Title Track 7.");

            var sfxBank = content.SfxBank ?? throw new InvalidOperationException("Wild3SfxBank did not load from SYS/SYS.BIN.");
            if (sfxBank.Clips.Count != 37)
                throw new InvalidOperationException($"Wild3SfxBank read {sfxBank.Clips.Count} clips, not 37.");
            byte[] sfxPcm = sfxBank.DecodeClipPcm16(4);
            if (sfxPcm.Length == 0) throw new InvalidOperationException("Wild3SfxBank clip 4 decoded empty PCM.");

            var sysArchive = new Wild3SysArchive(File.ReadAllBytes(Path.Combine(content.GlobalRoot, Installation.RetailInstallation.DiscFolder, Wild3SysArchive.File)));
            if (sysArchive.ExpandedBlocks.Count != 11 || sysArchive.ExpandedBlocks[1].Expanded.Length != 71680)
                throw new InvalidOperationException("Wild3SysArchive did not expand all 11 SYS.BIN blocks.");
            byte[] uiSheet = sysArchive.Decode4BppSheetRgba(2, 512, 0);
            if (uiSheet.Length != 512 * 280 * 4)
                throw new InvalidOperationException($"Wild3SysArchive decoded unexpected UI sheet size {uiSheet.Length}.");

            // Milestone 1: Verify all 8 dynamic opening FMVs, 4 intermission FMVs, and Ending FMV exist on disc.
            for (int ch = 0; ch < Runtime.RetailContent.OpeningMovieFiles.Length; ch++)
                if (!File.Exists(content.ResolveOpeningMovie(ch)))
                    throw new InvalidOperationException($"Missing retail opening FMV for chapter {ch}.");
            for (int st = 0; st < 4; st++)
                if (!File.Exists(content.ResolveIntermissionMovie(st)))
                    throw new InvalidOperationException($"Missing retail intermission FMV STOP0{st + 1}.PSS.");
            if (!File.Exists(content.EndingMovie))
                throw new InvalidOperationException("Missing retail ending FMV BGM/END001.PSS.");

            // Milestone 1: Full-length looping BGM decode (Track 0 = ~10.1s).
            using (FileStream fullBgm = File.OpenRead(content.BgmPath))
            {
                Wild3BgmDecoded decoded0 = bgm.DecodeTrackWithLoop(fullBgm, 0, maxSeconds: 0);
                if (decoded0.LoopEndSample < 400_000 || decoded0.LoopStartSample < 0)
                    throw new InvalidOperationException($"Full-track BGM decode failed on track 0: samples={decoded0.LoopEndSample}.");
            }

            // Milestone 1: 4-Drifter Prologue Selection screen contract + optional visual capture.
            screen.Settings.Hide();
            screen.OpenPrologueSelect();
            if (!screen.PrologueSelectOpen)
                throw new InvalidOperationException("TitleSequence.OpenPrologueSelect did not open Prologue Select.");
            screen.SelectPrologueIndex(1); // Jet Enduro -> d04.bin (Boy Who Broke In)
            if (!screen.SavePanelText.Contains("Girl in First Class", StringComparison.Ordinal)
                || !screen.SavePanelText.Contains("Boy Who Broke In", StringComparison.Ordinal)
                || !screen.SavePanelText.Contains("A Drifter Guardsman", StringComparison.Ordinal)
                || !screen.SavePanelText.Contains("A Suspicious Intruder", StringComparison.Ordinal))
                throw new InvalidOperationException($"TitleSequence Prologue Select did not surface retail 0x002E4E24 PrologueTitles: {screen.SavePanelText}");
            await Frames(2);
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-prologue-select=", StringComparison.Ordinal))
                {
                    string psPath = arg["--capture-prologue-select=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(psPath) ?? ".");
                    SaveScreen(psPath);
                }
            }
            string chosenStage = screen.ConfirmPrologueSelection(changeScene: false);
            if (chosenStage != "d04.bin" || content.World.Party.Count != 1 || content.World.Party[0].Name != "Jet" || content.World.StageModule < 0)
                throw new InvalidOperationException($"Prologue selection failed: stage={chosenStage}, party={content.World.Party.Count}, mod={content.World.StageModule}.");
            if (content.Catalog is { } catRestore) content.World.ConvergeFullParty(catRestore);
            content.World.StageModule = -1;

            // Phase 74: EX File Sound Test & 13-FMV Anime Theater contract + optional capture
            screen.OpenSoundTest();
            screen.CycleTheaterMovie(8); // STOP01.PSS (9/13)
            if (!screen.SoundTestOpen || screen.SelectedTheaterMovieName != "STOP01.PSS")
                throw new InvalidOperationException($"EX File Theater did not select STOP01.PSS (got {screen.SelectedTheaterMovieName}).");
            await Frames(2);
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-theater=", StringComparison.Ordinal))
                {
                    string thPath = arg["--capture-theater=".Length..];
                    Directory.CreateDirectory(Path.GetDirectoryName(thPath) ?? ".");
                    SaveScreen(thPath);
                }
            }
            screen.CloseSoundTest();

            // Phase 120: Optional visual capture of Save Data Management overlay
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--capture-save-manager=", StringComparison.Ordinal))
                {
                    string smPath = arg["--capture-save-manager=".Length..];
                    screen.OpenSaveManager();
                    await Frames(2);
                    Directory.CreateDirectory(Path.GetDirectoryName(smPath) ?? ".");
                    SaveScreen(smPath);
                    screen.CloseSaveManager();
                }
            }

            // Phase 255: Save Manager CopySelectedSaveSlot and DeleteSelectedSaveSlot contract.
            screen.OpenSaveManager();
            await Frames(1);
            if (!screen.SaveManagerOpen) throw new InvalidOperationException("SaveManagerOpen expected true.");
            // On an empty slot, CopySelectedSaveSlot returns false cleanly without throwing.
            int testSlot = screen.SelectedSaveSlot;
            screen.DeleteSelectedSaveSlot();
            if (screen.CopySelectedSaveSlot())
                throw new InvalidOperationException("CopySelectedSaveSlot should return false on an empty slot.");
            if (!screen.SavePanelText.Contains("Failed to copy saved data.", StringComparison.Ordinal)
                || !screen.SavePanelText.Contains("[Sq] Copy", StringComparison.Ordinal)
                || !screen.SavePanelText.Contains("[Tri] Delete", StringComparison.Ordinal))
                throw new InvalidOperationException($"TitleSequence Save Manager missing retail 0x002E4234 MemoryCardManageLabels: {screen.SavePanelText}");
            screen.CloseSaveManager();

            // Phase 265: SettingsDialog.ResetAudioGameplayDefaults and RetailContent.CopySaveSlot aliased-slot guard.
            var rc265 = GetNode<Wol.Games.Wild3.Runtime.RetailContent>("/root/RetailContent");
            rc265.BgmVolumeDb = -20f;
            rc265.SfxVolumeDb = -18f;
            rc265.AudioMuted = true;
            rc265.World.BattleSpeed = 3;
            rc265.World.AutoReload = true;
            rc265.World.SoundMono = true;
            rc265.World.CompassOff = true;
            rc265.World.BattleCommandFixed = true;
            rc265.World.CursorMemory = true;
            rc265.World.ScreenSaverOff = true;
            rc265.World.BattleManualActionOrder = true;
            rc265.World.ScreenOffsetX = 8;
            rc265.World.ScreenOffsetY = -6;
            screen.Settings.Open();
            screen.Settings.SelectTab(2);
            foreach (string toggleName in new[] { "SoundMonoToggle", "CompassOffToggle", "BattleCommandFixedToggle", "CursorMemoryToggle", "ScreenSaverOffToggle", "ManualActionOrderToggle" })
            {
                if (screen.Settings.FindChild(toggleName, true, false) is not CheckButton cb || !cb.ButtonPressed)
                    throw new InvalidOperationException($"SettingsDialog retail System toggle {toggleName} missing or not synced.");
            }
            if (screen.Settings.FindChild("ScreenOffsetXSlider", true, false) is not HSlider sx || Math.Abs(sx.Value - 8) > 0.01
                || screen.Settings.FindChild("ScreenOffsetYSlider", true, false) is not HSlider sy || Math.Abs(sy.Value - (-6)) > 0.01)
                throw new InvalidOperationException("SettingsDialog ScreenOffsetX/Y sliders missing or not synced.");
            screen.Settings.ResetAudioGameplayDefaults();
            if (rc265.BgmVolumeDb != -6f || rc265.SfxVolumeDb != -4f || rc265.AudioMuted || rc265.World.BattleSpeed != 2 || rc265.World.AutoReload
                || rc265.World.SoundMono || rc265.World.CompassOff || rc265.World.BattleCommandFixed || rc265.World.CursorMemory || rc265.World.ScreenSaverOff
                || rc265.World.BattleManualActionOrder || rc265.World.ScreenOffsetX != 0 || rc265.World.ScreenOffsetY != 0)
                throw new InvalidOperationException("SettingsDialog.ResetAudioGameplayDefaults did not restore retail defaults.");
            screen.Settings.Hide();
            foreach (string pss in Runtime.RetailContent.OpeningMovieFiles)
            {
                string titleDesc = TitleSequence.DescribeTheaterMovie(pss);
                if (titleDesc.StartsWith("Opening Variant", StringComparison.Ordinal))
                    throw new InvalidOperationException($"TitleSequence.DescribeTheaterMovie fell back to generic label for {pss}: {titleDesc}");
            }
            int savedChap = rc265.World.CurrentChapter;
            rc265.World.CurrentChapter = 3;
            if (screen.ResolveBootOpeningChapter() < 3)
                throw new InvalidOperationException($"TitleSequence.ResolveBootOpeningChapter did not reflect CurrentChapter=3 (got {screen.ResolveBootOpeningChapter()}).");
            rc265.World.CurrentChapter = savedChap;
            if (rc265.CopySaveSlot(0, -1))
                throw new InvalidOperationException("CopySaveSlot must reject aliased clamped slot indices (0 -> -1).");

            // Retail SCUS_972.03 SYS[12] Title UI SFX routing (0x8001 Confirm, 0x8002 Cancel, 0x8004 Cursor, 0x8005 Window Open).
            if (screen.LastTitleUiSfxId != Wild3Executable.UiConfirmSfxId)
                throw new InvalidOperationException($"Title prior confirm expected UiConfirmSfxId (0x8001), got 0x{screen.LastTitleUiSfxId:X4}.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_select", Pressed = true });
            if (screen.LastTitleUiSfxId != Wild3Executable.UiWindowOpenSfxId)
                throw new InvalidOperationException($"Title Sound Test open expected UiWindowOpenSfxId (0x8005), got 0x{screen.LastTitleUiSfxId:X4}.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_right", Pressed = true });
            if (screen.LastTitleUiSfxId != Wild3Executable.UiCursorSfxId)
                throw new InvalidOperationException($"Title Sound Test cursor expected UiCursorSfxId (0x8004), got 0x{screen.LastTitleUiSfxId:X4}.");
            screen._UnhandledInput(new InputEventAction { Action = "ps_cross", Pressed = true });
            if (screen.LastTitleUiSfxId != Wild3Executable.UiCancelSfxId)
                throw new InvalidOperationException($"Title Sound Test close expected UiCancelSfxId (0x8002), got 0x{screen.LastTitleUiSfxId:X4}.");

            screen.QueueFree();
            await Frames(2);

            // The boot, as the retail longplay shows it: the opening movie, then the Presents card, then the title.
            {
                var bootContent = GetNode<Runtime.RetailContent>("/root/RetailContent");
                bootContent.BootMoviePending = true;
                var boot = GD.Load<PackedScene>("res://scenes/title/title.tscn").Instantiate<TitleSequence>();
                AddChild(boot);
                await Frames(2);
                if (bootContent.BootMoviePending) throw new InvalidOperationException("The title does not take the boot's movie.");
                if (boot.Movie is null) throw new InvalidOperationException("Switching on does not play the opening movie.");
                boot._UnhandledInput(new InputEventAction { Action = "ps_start", Pressed = true });
                await Frames(2);
                if (!boot.ShowingBootCards) throw new InvalidOperationException("The boot's cards do not follow the opening movie.");
                if (!boot.AwaitingStart || boot.PushStartLit) throw new InvalidOperationException("The title shows during the boot's cards.");
                await Frames(TitleSequence.BootBlackFrames + TitleSequence.CardFadeFrames + 10);
                if (_capture.Length != 0)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    SaveScreen(Path.Combine(_capture, "boot_presents.png"));
                }
                if (boot.ShowingMediaVision) throw new InvalidOperationException("The MEDIA.VISION card shows over the Presents card.");
                await Frames(TitleSequence.CardHoldFrames + TitleSequence.CardFadeFrames + TitleSequence.MediaVisionGrowFrames + TitleSequence.MediaVisionArcFrames + 10);
                if (!boot.ShowingMediaVision) throw new InvalidOperationException("The MEDIA.VISION card (the attract stage's Picture 4) does not follow the Presents card.");
                if (_capture.Length != 0)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    SaveScreen(Path.Combine(_capture, "boot_mediavision.png"));
                }
                boot._UnhandledInput(new InputEventAction { Action = "ps_start", Pressed = true });
                await Frames(TitleSequence.IntroFrames + 4);
                if (boot.ShowingBootCards || !boot.AwaitingStart) throw new InvalidOperationException("Start does not skip the boot's cards to the title.");
                boot.QueueFree();
                await Frames(2);
            }

            // Retail New Game EX (SCUS_972.03 0x002E239C[56]) from TitleSequence Save Manager
            {
                var exTitle = new TitleSequence();
                AddChild(exTitle);
                await Frames(2);
                int exSlot = Runtime.RetailContent.SaveSlotCount - 1;
                content.DeleteSaveSlot(exSlot);
                exTitle.CycleSaveSlot(-1); // 0 -> SaveSlotCount - 1
                if (exTitle.StartNewGameExFromSelectedSlot(transitionScene: false)
                    || exTitle.LastTitleUiSfxId != Wild3Executable.UiErrorSfxId)
                    throw new InvalidOperationException($"Empty slot New Game EX should fail with UiErrorSfxId (got 0x{exTitle.LastTitleUiSfxId:X4}).");

                content.Catalog?.EnsureDefaultParty(content.World);
                content.World.Party[0].Level = 42;
                content.World.Gella = 12345;
                content.World.AdvanceStoryBeat(Wild3StoryBeat.GameCleared);
                content.SaveCampaign(exSlot);
                content.World.Party[0].Level = 1;
                content.World.Gella = 0;

                exTitle.OpenSaveManager();
                if (exTitle.SavePanelText.Contains("Stage #", StringComparison.Ordinal))
                    throw new InvalidOperationException($"TitleSequence Save Manager leaked raw Stage # ID: {exTitle.SavePanelText}");
                exTitle.OpenPrologueSelect();
                if (!exTitle.SavePanelText.Contains("Rapier Ez", StringComparison.Ordinal))
                    throw new InvalidOperationException($"TitleSequence Prologue Select missing retail 0x002D6774 ARM name Rapier Ez: {exTitle.SavePanelText}");
                exTitle.OpenSaveManager();
                exTitle.Settings.Open();
                if (exTitle.Settings.LastSettingsUiSfxId != Wild3Executable.UiWindowOpenSfxId)
                    throw new InvalidOperationException($"SettingsDialog.Open did not play UiWindowOpenSfxId (got 0x{exTitle.Settings.LastSettingsUiSfxId:X4}).");
                exTitle.Settings.SelectTab(2);
                if (exTitle.Settings.LastSettingsUiSfxId != Wild3Executable.UiCursorSfxId)
                    throw new InvalidOperationException($"SettingsDialog.SelectTab did not play UiCursorSfxId (got 0x{exTitle.Settings.LastSettingsUiSfxId:X4}).");
                exTitle.Settings.ResetAudioGameplayDefaults();
                if (exTitle.Settings.LastSettingsUiSfxId != Wild3Executable.UiConfirmSfxId)
                    throw new InvalidOperationException($"SettingsDialog.ResetAudioGameplayDefaults did not play UiConfirmSfxId (got 0x{exTitle.Settings.LastSettingsUiSfxId:X4}).");
                exTitle.Settings.Hide();
                if (exTitle.Settings.LastSettingsUiSfxId != Wild3Executable.UiCancelSfxId)
                    throw new InvalidOperationException($"SettingsDialog.Hide did not play UiCancelSfxId (got 0x{exTitle.Settings.LastSettingsUiSfxId:X4}).");
                if (!exTitle.StartNewGameExFromSelectedSlot(transitionScene: false)
                    || exTitle.LastTitleUiSfxId != Wild3Executable.UiConfirmSfxId
                    || content.World.Party[0].Level != 42
                    || content.World.Gella != 12345
                    || content.World.StoryBeat != Wild3StoryBeat.RunawayExpressIntro
                    || content.World.CurrentChapter != 0)
                    throw new InvalidOperationException($"New Game EX carryover failed: lv={content.World.Party[0].Level} gella={content.World.Gella} beat={content.World.StoryBeat} sfx=0x{exTitle.LastTitleUiSfxId:X4}.");
                content.DeleteSaveSlot(exSlot);
                exTitle.CloseSaveManager();
                RemoveChild(exTitle);
                exTitle.Free();
                await Frames(4);
            }

                        GD.Print("TITLE_CONTRACTS_OK: the startup logo, the menu's wording and the settings window read from the installed disc");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("TITLE_CONTRACTS_FAILED: " + error.ToString());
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
