// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Wol.Engine;
using Wol.Engine.Audio;
using Wol.Engine.Install.PS2;
using Wol.Engine.Media;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Runtime;
using Wol.Games.Wild3.Scenes.Stage;

namespace Wol.Games.Wild3.Scenes.Title;

/// <summary>
/// The title screen: the logo the disc defines, drawn with the disc's own background colours and lights, and the menu
/// the player chooses from, worded as the disc words it.
/// <para>
/// The logo is the "PS2X" block the retail executable holds: two lines of title over a background of four colours,
/// lit by three lights and the ambient light, all of them the disc's own values.
/// </para>
/// <para>
/// The menu is the disc's own front-end wording. Up and Down move the selection, Start or Circle confirms, and the
/// Settings item opens the shared settings window and the title waits while it is open.
/// </para>
/// </summary>
public partial class TitleSequence : Control
{
    /// <summary>The 640 by 448 picture the console shows in NTSC mode.</summary>
    public static readonly Vector2 ScreenSize = new(640, 448);

    /// <summary>
    /// The Load window writes in the executable's 16 by 16 face (style 4) at its own size: its widths are the
    /// longplay's (`New Game` 88 pixels, the card note 300).
    /// </summary>
    private const Wild3FontFace WindowFace = Wild3FontFace.Compact16;
    private const int FontSize = 16;

    /// <summary>The Load window's measures on the 640 by 448 screen, read off the retail longplay.</summary>
    private const float CardTop = 103, CardStep = 87, FileLeft = 22, FileStep = 40;

    /// <summary>The Load window's colours, read off the retail longplay: tan panels with dark stripes and edges.</summary>
    private static readonly Color WindowTan = new(0.569f, 0.498f, 0.306f), WindowStripe = new(0.522f, 0.463f, 0.263f),
        WindowEdge = new(0.23f, 0.13f, 0.01f), WindowInk = new(0.18f, 0.106f, 0.0f), WindowLight = new(0.86f, 0.80f, 0.62f),
        SlotInk = new(0.02f, 0.24f, 0.0f), CursorLight = new(0.98f, 0.94f, 0.76f),
        WindowGap = new(0.62f, 0.56f, 0.36f);
    /// <summary>Where the console draws the attract stage's logo and legal lines on its 640x448 picture (measured off a retail longplay).</summary>
    private const int LogoLeft = 0, LogoTop = 28, LegalTop = 392;
    /// <summary>
    /// After Start the console fades the logo out linearly over 120 frames, holds black for 15, then shows the menu window
    /// in a single frame (measured off a retail longplay at 60 frames a second).
    /// </summary>
    public const int LogoFadeFrames = 120, MenuDelayFrames = 15;

    /// <summary>
    /// The boot after the opening movie, measured off a retail longplay at 60 frames a second: 240 frames of black, the
    /// "Sony Computer Entertainment America Presents" card (120 frames in, 180 held, 120 out), the MEDIA.VISION card,
    /// then 70 frames of black before the title.
    /// </summary>
    public const int BootBlackFrames = 240, CardFadeFrames = 120, CardHoldFrames = 180, CardGapFrames = 70;

    /// <summary>
    /// The MEDIA.VISION card, measured off the retail longplay: it follows the Presents card's fade with no gap, its logo
    /// grows up from its baseline over 136 frames, the blue arc sweeps in from the left two pixels a frame for 176, the
    /// card holds 152 and fades out over 112.
    /// </summary>
    public const int MediaVisionGrowFrames = 136, MediaVisionArcFrames = 176, MediaVisionHoldFrames = 152, MediaVisionFadeFrames = 112;
    public const int MediaVisionFrames = MediaVisionGrowFrames + MediaVisionArcFrames + MediaVisionHoldFrames + MediaVisionFadeFrames;

    /// <summary>
    /// The attract stage's Picture 4 is the MEDIA.VISION card, a 512 by 256 sheet: the plain logo in its upper 128 rows
    /// and the logo with its arc in its lower 128. The console draws a half at (138, 139).
    /// </summary>
    private const int MediaVisionPicture = 4, MediaVisionWidth = 512, MediaVisionHalf = 128, MediaVisionArcStep = 2;
    private static readonly Vector2 MediaVisionAt = new(138, 139);

    /// <summary>The title arrives with its logo shrinking from 2.5 times to its own size over 8 frames.</summary>
    public const int IntroFrames = 8;
    private const float IntroScale = 2.5f;

    /// <summary>"PUSH START button" blinks 30 frames on and 30 off while the title waits for Start.</summary>
    public const int BlinkFrames = 30;

    /// <summary>Where the logo's own centre sits: the shrink of the title's arrival is about this point.</summary>
    private static readonly Vector2 LogoCentre = new(320, 155);

    private RetailContent _content = null!;
    private Control _menu = null!;
    private Control _titlePicture = null!;
    private Control? _logo, _presents, _mediaVision, _mediaVisionArc;
    private TextureRect? _pushStart;
    private int _startFrames = -1, _bootCardFrames = -1, _introFrames = -1, _blinkFrames;
    private bool _bootSequence;

    /// <summary>True while the boot shows its cards between the opening movie and the title.</summary>
    public bool ShowingBootCards => _bootCardFrames >= 0;

    /// <summary>True while the boot shows the MEDIA.VISION card.</summary>
    public bool ShowingMediaVision => _mediaVision is { Visible: true };

    /// <summary>Whether "PUSH START button" is lit on this frame.</summary>
    public bool PushStartLit => _pushStart is { Visible: true };

    /// <summary>True while the title shows only its logo and waits for Start, as the retail title does.</summary>
    public bool AwaitingStart { get; private set; } = true;

    /// <summary>True from Start until the menu window appears: the logo fades out and the screen holds black.</summary>
    public bool LeavingLogo => _startFrames >= 0;
    private Label[] _labels = Array.Empty<Label>();
    private SettingsDialog _settings = null!;
    private Label _notice = null!;
    private Label? _slotLabel;
    private Panel? _menuCursor, _fileCursor, _answerCursor;
    private Control _files = null!;
    private Control? _newGameQuestion;

    /// <summary>True while the window asks "Start a new game?".</summary>
    public bool AskingNewGame => _newGameQuestion is { Visible: true };

    /// <summary>The answer the cursor is on while the window asks: true for YES. It starts on NO.</summary>
    public bool AnswerYes { get; private set; }
    private readonly Label[] _cardNotes = new Label[RetailContent.SaveCardCount];
    private readonly Control[] _fileIcons = new Control[RetailContent.SaveSlotCount];

    /// <summary>True while the cursor is on the Memory Cards' files rather than on the window's choices.</summary>
    public bool ChoosingFile { get; private set; }
    private PanelContainer? _savePanel;
    private TextureRect? _savePanelTab;
    private Label? _savePanelTabLabel;
    private Label? _savePanelLabel;
    private HBoxContainer? _prologueStrip;
    private readonly PanelContainer[] _prologueCards = new PanelContainer[4];
    private readonly TextureRect[] _prologuePortraits = new TextureRect[4];
    private readonly Label[] _prologueCardLabels = new Label[4];
    private bool _soundTestOpen;
    private int _soundTestCursor = 1;
    private int _theaterCursor;
    private string _exFileStatus = "";
    private static readonly string[] TheaterMovies =
    [
        "OPEN01.PSS", "OPEN02.PSS", "OPEN03.PSS", "OPEN05.PSS",
        "OPEN07.PSS", "OPEN09.PSS", "OPEN10.PSS", "OPEN12.PSS",
        "STOP01.PSS", "STOP02.PSS", "STOP03.PSS", "STOP04.PSS",
        "END001.PSS",
    ];
    public string SelectedTheaterMovieName => TheaterMovies[_theaterCursor];
    private bool _prologueSelectOpen;
    private string _saveManagerStatus = "";
    public bool SaveManagerOpen => _savePanel?.Visible == true && !_soundTestOpen && !_prologueSelectOpen;
    public bool SoundTestOpen => _savePanel?.Visible == true && _soundTestOpen;
    public bool PrologueSelectOpen => _savePanel?.Visible == true && _prologueSelectOpen;
    public string SavePanelText => _savePanelLabel?.Text ?? "";
    public int SelectedPrologue { get; private set; }

    private static readonly (string Drifter, string Subtitle, string Stage, string Gear)[] PrologueChoices =
    [
        ("Virginia Maxwell", "Gob's Hideout", "d01.bin", "Rapier Ez / Tindercrest"),
        ("Jet Enduro",       "Doomed to Obscurity", "d04.bin", "Airget-lamh B/V2 / Boomerang"),
        ("Clive Winslett",   "Den of Miasma", "d02.bin", "Gungnir HAG35 / Bombs"),
        ("Gallows Carradine","Fallen Sanctuary", "d03.bin", "Coyote M17F Mod / Freezer"),
        ("Runaway Express",  "Fateful Encounter", "d50.bin", "All 4 Drifters"),
    ];
    private AudioDirector? _audio;
    private int _selected;
    private bool _confirm, _moveBack, _moveNext, _moveUp, _moveDown;
    private float _idleSeconds;

    /// <summary>Seconds of title-screen inactivity before the retail opening movie attract loop plays.</summary>
    public const float IdleAttractSeconds = 30f;

    /// <summary>The selected item's index, for checks.</summary>
    public int Selected => _selected;

    /// <summary>The labels the menu shows, for checks.</summary>
    public IReadOnlyList<string> Labels
    {
        get
        {
            var labels = new string[_labels.Length];
            for (int index = 0; index < _labels.Length; index++) labels[index] = _labels[index].Text;
            return labels;
        }
    }

    /// <summary>The settings window the Settings item opens, for checks.</summary>
    public SettingsDialog Settings => _settings;

    /// <summary>The movie playing over the title, when one is playing.</summary>
    public MoviePlayer? Movie { get; private set; }

    /// <summary>The notice the screen shows when the title cannot be read, for checks.</summary>
    public string Notice => _notice.Text;

    /// <summary>True when the retail Sony/Media.Vision legal &amp; PUSH START sheet (slice 904, Picture 0) is mounted.</summary>
    public bool HasLegalBanner { get; private set; }

    /// <summary>The chosen file: card <c>n</c>'s file <c>f</c> is <c>n * 15 + f</c>.</summary>
    public int SelectedSaveSlot { get; private set; }

    /// <summary>Cycles <see cref="SelectedSaveSlot"/> across the 30 files of the two Memory Cards.</summary>
    public int CycleSaveSlot(int delta)
    {
        SelectedSaveSlot = ((SelectedSaveSlot + delta) % RetailContent.SaveSlotCount + RetailContent.SaveSlotCount) % RetailContent.SaveSlotCount;
        _saveManagerStatus = "";
        Highlight();
        if (SaveManagerOpen) RefreshSaveManager();
        return SelectedSaveSlot;
    }

    /// <summary>Opens the retail 4-Drifter Prologue Selection screen after the New Game opening movie.</summary>
    public void OpenPrologueSelect()
    {
        if (_savePanel is null) return;
        SelectedPrologue = _content.World.NextUncompletedPrologue();
        _soundTestOpen = false;
        _prologueSelectOpen = true;
        if (_savePanelTab is not null) _savePanelTab.Visible = true;
        if (_savePanelTabLabel is not null) { _savePanelTabLabel.Text = "Prologue"; _savePanelTabLabel.Visible = true; }
        _savePanel.Visible = true;
        if (_menu is not null) _menu.Visible = false;
        RefreshPrologueSelect();
    }

    public void ClosePrologueSelect()
    {
        _prologueSelectOpen = false;
        if (_savePanelTab is not null) _savePanelTab.Visible = false;
        if (_savePanelTabLabel is not null) _savePanelTabLabel.Visible = false;
        if (_savePanel is not null) _savePanel.Visible = false;
        if (_menu is not null) _menu.Visible = true;
    }

    public int SelectPrologueIndex(int delta)
    {
        int n = PrologueChoices.Length;
        SelectedPrologue = ((SelectedPrologue + delta) % n + n) % n;
        if (PrologueSelectOpen) RefreshPrologueSelect();
        return SelectedPrologue;
    }

    /// <summary>Configures the solo prologue party (or converged 4-drifter party) and enters the chosen prologue stage.</summary>
    public string ConfirmPrologueSelection(bool changeScene = true)
    {
        int choice = Math.Clamp(SelectedPrologue, 0, PrologueChoices.Length - 1);
        string stageFile = PrologueChoices[choice].Stage;
        if (_content.Catalog is { } catalog)
        {
            if (choice < 4) _content.World.SetPrologueSoloParty(catalog, choice);
            else _content.World.ConvergeFullParty(catalog);
        }
        _content.World.MapSlice = -1;
        _content.World.StageModule = -1;
        if (_content.Interpreter is { } interp)
        {
            for (int i = 0; i < interp.Stages.Count; i++)
            {
                if (string.Equals(interp.Stages[i].Name, stageFile, StringComparison.OrdinalIgnoreCase))
                {
                    _content.World.StageModule = i;
                    break;
                }
            }
        }
        ClosePrologueSelect();
        if (changeScene)
        {
            _audio?.StopMusic();
            _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
        }
        return stageFile;
    }

    private void RefreshPrologueSelect()
    {
        if (_savePanelLabel is null) return;
        if (_prologueStrip is not null) _prologueStrip.Visible = true;
        for (int i = 0; i < 4; i++)
        {
            if (_prologueCards[i] is null) continue;
            bool selCard = SelectedPrologue == i || SelectedPrologue == 4;
            bool cleared = (_content.World.CompletedPrologues & (1 << i)) != 0;
            if (_prologueCards[i].GetThemeStylebox("panel") is StyleBoxFlat csb)
            {
                csb.BorderColor = selCard ? SlotInk : WindowEdge;
                csb.BgColor = selCard ? new Color(0.66f, 0.58f, 0.36f, 0.98f) : WindowStripe;
            }
            if (_prologuePortraits[i].Texture is null && _content.LoadPortraitTile(i % 4) is { } portrait)
                _prologuePortraits[i].Texture = portrait;
            _prologueCardLabels[i].Text = $"{(SelectedPrologue == i ? ">" : "")}{DrifterShortNames[i]}{(cleared ? "*" : "")}";
            _prologueCardLabels[i].Modulate = selCard ? SlotInk : WindowInk;
        }
        var lines = new List<string>
        {
            $"=== SELECT DRIFTER PROLOGUE (NEW GAME) [{_content.World.CompletedPrologueCount}/4] ===",
            "Choose whose story begins first on Filgaia:",
            "",
        };
        string ResolvePrologueTitle(int idx, string fallback) =>
            _content.Executable is { PrologueTitles: { } titles } && idx >= 0 && idx < titles.Count && titles[idx].Length > 0
                ? titles[idx] : fallback;
        for (int i = 0; i < PrologueChoices.Length; i++)
        {
            var (drifter, sub, stage, gear) = PrologueChoices[i];
            string retailTitle = i < 4 ? ResolvePrologueTitle(i, sub) : sub;
            string cursor = i == SelectedPrologue ? ">" : " ";
            string done = i < 4 && (_content.World.CompletedPrologues & (1 << i)) != 0 ? " [CLEAR]" : "";
            lines.Add($"{cursor} {i + 1}. {drifter,-18} - {retailTitle}{done}");
        }
        int selIdx = Math.Clamp(SelectedPrologue, 0, PrologueChoices.Length - 1);
        var sel = PrologueChoices[selIdx];
        string selTitle = selIdx < 4 ? ResolvePrologueTitle(selIdx, sel.Subtitle) : sel.Subtitle;
        lines.Add("");
        string selGear = sel.Gear;
        if (selIdx < 4 && _content.Executable is { } pExe)
        {
            string arm = selIdx < pExe.ArmWeaponNames.Count && pExe.ArmWeaponNames[selIdx].Length > 0 ? pExe.ArmWeaponNames[selIdx] : "";
            int toolIdx = selIdx * 3;
            string tool = toolIdx < pExe.FieldToolNames.Count && pExe.FieldToolNames[toolIdx].Length > 0 ? pExe.FieldToolNames[toolIdx] : "";
            if (arm.Length > 0 && tool.Length > 0) selGear = $"{arm} / {tool}";
        }
        lines.Add($"Story: {selTitle} ({sel.Subtitle})");
        lines.Add($"Gear:  {selGear}");
        lines.Add("");
        lines.Add("[Up/Down] Select  [Circle] Begin  [Cross] Back");
        _savePanelLabel.Text = string.Join("\n", lines);
    }

    public void OpenSaveManager()
    {
        if (_savePanel is null) return;
        _soundTestOpen = false;
        _prologueSelectOpen = false;
        _saveManagerStatus = "";
        if (_prologueStrip is not null) _prologueStrip.Visible = false;
        if (_savePanelTab is not null) _savePanelTab.Visible = true;
        if (_savePanelTabLabel is not null) { _savePanelTabLabel.Text = "Save"; _savePanelTabLabel.Visible = true; }
        _savePanel.Visible = true;
        if (_menu is not null) _menu.Visible = false;
        RefreshSaveManager();
    }

    /// <summary>Closes the Memory Card Save Data Management overlay.</summary>
    public void CloseSaveManager()
    {
        _soundTestOpen = false;
        if (_savePanelTab is not null) _savePanelTab.Visible = false;
        if (_savePanelTabLabel is not null) _savePanelTabLabel.Visible = false;
        if (_savePanel is not null) _savePanel.Visible = false;
        if (_menu is not null) _menu.Visible = true;
    }

    /// <summary>Opens the EX File Sound Test / Jukebox overlay for all 126 tracks in BGM/WA3BGM.DAT.</summary>
    public void OpenSoundTest()
    {
        if (_savePanel is null) return;
        _soundTestOpen = true;
        _prologueSelectOpen = false;
        if (_prologueStrip is not null) _prologueStrip.Visible = false;
        if (_savePanelTab is not null) _savePanelTab.Visible = true;
        if (_savePanelTabLabel is not null) { _savePanelTabLabel.Text = "EX File"; _savePanelTabLabel.Visible = true; }
        _savePanel.Visible = true;
        if (_menu is not null) _menu.Visible = false;
        RefreshSoundTest();
    }

    /// <summary>Closes the EX File Sound Test / Jukebox overlay.</summary>
    public void CloseSoundTest()
    {
        _soundTestOpen = false;
        if (_savePanelTab is not null) _savePanelTab.Visible = false;
        if (_savePanelTabLabel is not null) _savePanelTabLabel.Visible = false;
        if (_savePanel is not null) _savePanel.Visible = false;
        if (_menu is not null) _menu.Visible = true;
    }

    public int CycleTheaterMovie(int delta)
    {
        _theaterCursor = (_theaterCursor + delta + TheaterMovies.Length) % TheaterMovies.Length;
        RefreshSoundTest();
        return _theaterCursor;
    }

    public bool PlaySelectedTheaterMovie()
    {
        if (_content is null) return false;
        string path = Path.Combine(Path.GetDirectoryName(_content.OpeningMovie) ?? "", TheaterMovies[_theaterCursor]);
        if (!File.Exists(path)) return false;
        CloseSoundTest();
        _audio?.SuspendMusic();
        var player = new MoviePlayer { Name = "EX File Theater Movie" };
        player.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(player);
        player.Start(PS2Movie.Open(path));
        Movie = player;
        return true;
    }

    private string DescribeBgmTrack(int track)
    {
        string? discLabel = _content?.Bgm?.MusicBoxLabel(track);
        string desc = track switch
        {
            1 => "Advanced Wind (Opening Theme)",
            Wild3BgmArchive.TitleTrack => "Western Wind (Title)",
            Wild3BgmArchive.OverworldFootTrack => "Filgaia Overworld (Foot / Horse)",
            Wild3BgmArchive.OverworldSandcraftTrack => "Sea of Sand (Sandcraft)",
            Wild3BgmArchive.OverworldLombardiaTrack => "Wings of Lombardia (Flight)",
            Wild3BgmArchive.NormalBattleTrack => "Gunmetal Action (Normal Battle)",
            Wild3BgmArchive.AmbushBattleTrack => "Ambush / Pinched Battle",
            Wild3BgmArchive.BossBattleTrack => "Fate Breaker (Boss Battle)",
            Wild3BgmArchive.LombardiaBattleTrack => "Lombardia Aerial Battle",
            Wild3BgmArchive.SandcraftBattleTrack => "Special Battle (BATTLE_08)",
            Wild3BgmArchive.VictoryTrack => "Victory Fanfare",
            Wild3BgmArchive.DefeatTrack => "Defeat / Game Over",
            _ => discLabel ?? $"BGM Archive Track #{track:D3}",
        };
        return discLabel is not null && !string.Equals(discLabel, desc, StringComparison.Ordinal)
            ? $"{discLabel} - {desc}"
            : desc;
    }

    /// <summary>Retail display title for each of the 13 <c>BGM/*.PSS</c> anime FMVs on the US disc.</summary>
    public static string DescribeTheaterMovie(string file) => Path.GetFileName(file).ToUpperInvariant() switch
    {
        "OPEN01.PSS" => "Opening Anime I - Prologue (Advanced Wind)",
        "OPEN02.PSS" => "Opening Anime II - Chapter 1: Filgaia",
        "OPEN03.PSS" => "Opening Anime III - Chapter 2: Prophets",
        "OPEN05.PSS" => "Opening Anime IV - Chapter 2: Sandcraft",
        "OPEN07.PSS" => "Opening Anime V - Chapter 3: Siegfried",
        "OPEN09.PSS" => "Opening Anime VI - Chapter 3: Dragon Fossils",
        "OPEN10.PSS" => "Opening Anime VII - Chapter 4: Filgaia Reborn",
        "OPEN12.PSS" => "Opening Anime VIII - Finale: Beatrice",
        "STOP01.PSS" => "Intermission I - Virginia",
        "STOP02.PSS" => "Intermission II - Jet",
        "STOP03.PSS" => "Intermission III - Clive",
        "STOP04.PSS" => "Intermission IV - Gallows",
        "END001.PSS" => "True Ending - Filgaia Reborn",
        _ => $"Opening Variant ({Path.GetFileNameWithoutExtension(file).ToUpperInvariant()})",
    };

    /// <summary>Spends 1 EX File Key from the EX File overlay to unlock the next locked extra.</summary>
    public Wild3ExUnlock UnlockNextExFileExtra()
    {
        if (_content is null) return Wild3ExUnlock.None;
        Wild3ExUnlock unlocked = _content.World.UnlockNextExExtra();
        _exFileStatus = unlocked != Wild3ExUnlock.None
            ? $"Unlocked {Wild3World.FormatExExtraLabel(unlocked, _content.Executable)}! ({_content.World.UnlockedExCount}/8)"
            : (_content.World.UnlockedExCount >= 8 ? "All 8 EX File extras unlocked!" : "Need 1 EX File Key to unlock.");
        RefreshSoundTest();
        return unlocked;
    }

    private void RefreshSoundTest()
    {
        if (_savePanelLabel is null || _content is null) return;
        double dur = _content.GetBgmTrackDuration(_soundTestCursor);
        string playing = CurrentSoundTestTrack >= 0 ? $"#{CurrentSoundTestTrack:D3}" : $"#{Wild3BgmArchive.TitleTrack:D3}";
        string mute = _content.AudioMuted ? "MUTED" : "ON";
        var lines = new List<string>
        {
            $"=== EX FILE SOUND TEST & ANIME THEATER ===   EX Keys: {_content.World.TotalExFileKeys}",
            $"Unlocked ({_content.World.UnlockedExCount}/8): {_content.World.FormatUnlockedExExtras(_content.Executable)}",
            "----------------------------------------",
            $">> BGM #{_soundTestCursor:D3}/{Wild3BgmArchive.TrackCount - 1:D3}: {DescribeBgmTrack(_soundTestCursor)} ({TimeSpan.FromSeconds(dur).ToString(@"mm\:ss")})",
            $"   Playing: {playing}  Audio: [{mute}]",
            "",
            $"Anime Theater ({_theaterCursor + 1}/{TheaterMovies.Length} retail .PSS FMVs):",
        };
        int start = Math.Clamp(_theaterCursor - 2, 0, Math.Max(0, TheaterMovies.Length - 5));
        int end = Math.Min(TheaterMovies.Length, start + 5);
        for (int i = start; i < end; i++)
        {
            string cur = i == _theaterCursor ? ">>" : "  ";
            lines.Add($"{cur} {i + 1,2}. {DescribeTheaterMovie(TheaterMovies[i])}");
        }
        if (_content.Executable is { MenuHelps.Count: > 55 })
        {
            string fmvFile = Path.GetFileName(TheaterMovies[_theaterCursor]);
            string movieHelp = fmvFile.StartsWith("END", StringComparison.OrdinalIgnoreCase)
                ? _content.Executable.MenuHelps[55]
                : _content.Executable.MenuHelps[54];
            if (movieHelp.Length > 0) lines.Add(movieHelp);
        }
        if (_exFileStatus.Length > 0) lines.Add(_exFileStatus);
        lines.Add("----------------------------------------");
        lines.Add("[L/R] BGM [O] Play [U/D] FMV [Sq] Watch [L1] Unlock [M] Mute [X] Back");
        _savePanelLabel.Text = string.Join("\n", lines);
    }

    private void RefreshSaveManager()
    {
        if (_savePanelLabel is null || _content is null) return;
        string smTitle = _content.Executable is { MemoryCardLabels.Count: > 3 } && _content.Executable.MemoryCardLabels[3].Length > 0
            ? _content.Executable.MemoryCardLabels[3].ToUpperInvariant()
            : "SAVE DATA MANAGEMENT";
        var lines = new List<string>
        {
            $"{smTitle} - MEMORY CARD (PS2)",
            "----------------------------------------",
        };
        Wild3SaveSummary? selectedInfo = null;
        int firstShown = Math.Clamp(SelectedSaveSlot - 4, 0, RetailContent.SaveSlotCount - 9);
        for (int s = firstShown; s < firstShown + 9; s++)
        {
            string cur = s == SelectedSaveSlot ? ">>" : "  ";
            if (_content.ReadSaveSlotSummary(s) is not { } info)
                lines.Add($"{cur} Slot {s + 1}: (Empty)");
            else
            {
                if (s == SelectedSaveSlot) selectedInfo = info;
                int sec = Math.Max(0, (int)info.PlayTimeSeconds);
                string chTag = info.Chapter == 0 ? "Prol" : $"Ch.{info.Chapter}";
                string clearTag = info.GameCleared ? " [CLEAR*]" : "";
                lines.Add($"{cur} Slot {s + 1}: {info.LeaderName,-8} Lv{info.LeaderLevel,2} {chTag,-4} {info.Gella,6}G {sec / 3600:00}:{(sec % 3600) / 60:00}:{sec % 60:00}{clearTag}");
            }
        }
        lines.Add("----------------------------------------");
        if (selectedInfo is { } sel)
        {
            int filled = Math.Clamp((int)Math.Round(sel.CompletionPercent / 100f * 10f), 0, 10);
            string meter = "[" + new string('*', filled) + new string('-', 10 - filled) + "]";
            string chName = sel.Chapter == 0 ? "Prologue" : $"Chapter {sel.Chapter}";
            string ngBadge = sel.GameCleared ? "  [NG+ CLEAR]" : "";
            lines.Add($"Selected Slot {SelectedSaveSlot + 1}: {sel.LeaderName} (Lv{sel.LeaderLevel}) - {chName}{ngBadge}");
            string locTitle = "Filgaia";
            if (_content.Interpreter is { Stages: { } stList }
                && sel.StageModule >= 0 && sel.StageModule < stList.Count
                && _content.StageTitles is { } sTitles
                && sTitles.TryGet(Wild3StageTitle.IdOf(stList[sel.StageModule].Name), out string stTitle)
                && stTitle.Length > 0)
                locTitle = stTitle;
            lines.Add($"Filgaia: {meter} {sel.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%  {locTitle}  Bestiary:{sel.DefeatedMonsters}/440  EX:{sel.ExFileKeys}");
            if (sel.GameCleared && _content.Executable is { MenuHelps.Count: > 56 } && _content.Executable.MenuHelps[56].Length > 0)
                lines.Add(_content.Executable.MenuHelps[56]);
        }
        else
        {
            lines.Add($"Selected Slot {SelectedSaveSlot + 1}: Empty Memory Card Block");
            lines.Add("Ready for New Save Data or Slot Copy.");
        }
        var mgmt = _content.Executable?.MemoryCardManageLabels;
        string Mgmt(int idx, string fb) => mgmt is not null && idx < mgmt.Count && mgmt[idx].Length > 0 ? mgmt[idx] : fb;
        lines.Add(_saveManagerStatus.Length > 0 ? _saveManagerStatus : Mgmt(0, "Please select a process."));
        lines.Add("----------------------------------------");
        string exPrompt = selectedInfo is { GameCleared: true } ? "  [L1] New Game EX" : "";
        lines.Add($"[U/D] Slot  [O] Load{exPrompt}  [Sq] {Mgmt(1, "Copy")}  [Tri] {Mgmt(2, "Delete")}  [X] Back");
        _savePanelLabel.Text = string.Join("\n", lines);
    }

    /// <summary>Copies the selected Memory Card save slot into the next slot and refreshes the overlay.</summary>
    public bool CopySelectedSaveSlot()
    {
        int dst = (SelectedSaveSlot + 1) % RetailContent.SaveSlotCount;
        bool copied = _content.CopySaveSlot(SelectedSaveSlot, dst);
        var mgmt = _content.Executable?.MemoryCardManageLabels;
        string copyOk = mgmt is { Count: > 5 } && mgmt[5].Length > 0 ? mgmt[5] : "Copying saved data.";
        string copyFail = mgmt is { Count: > 7 } && mgmt[7].Length > 0 ? mgmt[7] : "Failed to copy saved data.";
        _saveManagerStatus = copied
            ? $"{copyOk} (Slot {SelectedSaveSlot + 1} -> Slot {dst + 1})"
            : $"{copyFail} (Slot {SelectedSaveSlot + 1} empty)";
        Highlight();
        if (SaveManagerOpen) RefreshSaveManager();
        return copied;
    }

    /// <summary>
    /// Starts retail <c>New Game EX</c> (<c>SCUS_972.03 0x002E239C[56]</c>: carry over current party Level, Gella,
    /// EX File Keys, and Bestiary while restarting story progression) from a <c>[CLEAR*]</c> Memory Card slot.
    /// </summary>
    public bool StartNewGameExFromSelectedSlot(bool transitionScene = true)
    {
        if (_content is null) return false;
        if (_content.ReadSaveSlotSummary(SelectedSaveSlot) is not { GameCleared: true })
        {
            _saveManagerStatus = "Select a [CLEAR*] slot to start New Game EX.";
            PlayTitleUiSfx(Wild3Executable.UiErrorSfxId);
            if (SaveManagerOpen) RefreshSaveManager();
            return false;
        }
        if (!_content.LoadCampaign(SelectedSaveSlot))
        {
            _saveManagerStatus = $"Could not load Slot {SelectedSaveSlot + 1}.";
            PlayTitleUiSfx(Wild3Executable.UiErrorSfxId);
            if (SaveManagerOpen) RefreshSaveManager();
            return false;
        }
        _content.World.StartNewGamePlus();
        _saveManagerStatus = "New Game EX started! Level, Gella, Bestiary & EX Keys carried over.";
        PlayTitleUiSfx(Wild3Executable.UiConfirmSfxId);
        if (transitionScene)
        {
            CloseSaveManager();
            _audio?.StopMusic();
            _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
        }
        else if (SaveManagerOpen)
        {
            RefreshSaveManager();
        }
        return true;
    }

    /// <summary>Deletes the currently selected Memory Card save slot and refreshes the slot preview.</summary>
    public bool DeleteSelectedSaveSlot()
    {
        bool deleted = _content.DeleteSaveSlot(SelectedSaveSlot);
        var mgmt = _content.Executable?.MemoryCardManageLabels;
        string delOk = mgmt is { Count: > 6 } && mgmt[6].Length > 0 ? mgmt[6] : "Deleting saved data.";
        string delFail = mgmt is { Count: > 8 } && mgmt[8].Length > 0 ? mgmt[8] : "Failed to delete saved data.";
        _saveManagerStatus = deleted
            ? $"{delOk} (Slot {SelectedSaveSlot + 1})"
            : $"{delFail} (Slot {SelectedSaveSlot + 1} empty)";
        Highlight();
        if (SaveManagerOpen) RefreshSaveManager();
        return deleted;
    }

    /// <summary>Applies <see cref="RetailContent.BgmVolumeDb"/> and <see cref="RetailContent.SfxVolumeDb"/> to live title players.</summary>
    public void SyncAudioVolumes()
    {
        _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
        _audio?.AdvancePresentation();
    }

    /// <summary>Toggles master audio mute on <see cref="RetailContent"/> and updates live players.</summary>
    public bool ToggleAudioMute()
    {
        _content.AudioMuted = !_content.AudioMuted;
        SyncAudioVolumes();
        return _content.AudioMuted;
    }

    /// <summary>Most recent track index played in EX File Sound Test, or -1 if none.</summary>
    public int CurrentSoundTestTrack { get; private set; } = -1;

    /// <summary>Plays track <paramref name="trackIndex"/> (0..125) from <c>BGM/WA3BGM.DAT</c> in EX File Sound Test mode.</summary>
    public bool PlaySoundTestTrack(int trackIndex)
    {
        if (trackIndex < 0 || trackIndex >= Wild3BgmArchive.TrackCount) return false;
        if (_content.LoadBgmTrack(trackIndex, maxSeconds: 0) is not { } stream) return false;
        _audio?.StopMusic();
        _audio?.PlayMusic(stream, $"bgm:{trackIndex}", _content.EffectiveBgmVolumeLinear);
        CurrentSoundTestTrack = trackIndex;
        if (_slotLabel is not null)
        {
            double dur = _content.GetBgmTrackDuration(trackIndex);
            _slotLabel.Text = $"Sound Test: Track #{trackIndex:D3} ({TimeSpan.FromSeconds(dur).ToString(@"mm\:ss")})";
        }
        return true;
    }

    public override void _Ready()
    {
        _content = GetNode<RetailContent>("/root/RetailContent");
        _audio = GetNodeOrNull<AudioDirector>("/root/AudioDirector");
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1 });

        var frame = new AspectRatioContainer { Ratio = 4f / 3f, StretchMode = AspectRatioContainer.StretchModeEnum.Fit, AnchorRight = 1, AnchorBottom = 1 };
        AddChild(frame);

        _notice = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, AnchorRight = 1, AnchorBottom = 1 };
        AddChild(_notice);

        _settings = new SettingsDialog { Name = "Settings" };
        AddChild(_settings);

        if (_content.TitleScreen is not { } title)
        {
            _notice.Text = _content.Failure;
            _notice.Visible = true;
            return;
        }
        BuildScreen(title, frame);
        if (_content.BootMoviePending)
        {
            // switched on: the opening movie, then the boot's cards, then the title
            _content.BootMoviePending = false;
            _bootSequence = true;
            _titlePicture.Visible = false;
            if (File.Exists(_content.OpeningMovie)) StartOpeningMovie();
            else BeginBootCards();
        }
        else BeginIntro();
    }

    /// <summary>Builds the screen: the logo in its own picture, and the menu over it.</summary>
    private void BuildScreen(Wild3Title title, AspectRatioContainer frame)
    {
        var picture = new SubViewport
        {
            Size = new Vector2I((int)ScreenSize.X, (int)ScreenSize.Y),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        frame.AddChild(picture);

        // The console's own picture, shown on a 4:3 screen.
        frame.AddChild(new TextureRect
        {
            Texture = picture.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorRight = 1,
            AnchorBottom = 1,
        });

        // The console's title picture, as the retail longplay shows it: black, the attract stage's gold logo
        // (slice 904, Pictures 1-3 side by side) and the two legal lines out of Picture 0, all at 1:1 on 640x448.
        picture.AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        _titlePicture = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        picture.AddChild(_titlePicture);
        IReadOnlyList<Wild3PictureSheet>? attract = _content.LoadAttractPictures();
        bool hasRetailArt = attract is not null && attract.Count > 3
            && attract[0].Sized && attract[1].Sized && attract[2].Sized && attract[3].Sized;
        if (hasRetailArt)
        {
            _logo = new Control { Size = ScreenSize, PivotOffset = LogoCentre, MouseFilter = MouseFilterEnum.Ignore };
            _titlePicture.AddChild(_logo);
            for (int part = 0; part < 3; part++)
            {
                Wild3PictureSheet sheet = attract![1 + part];
                _logo.AddChild(new TextureRect
                {
                    Texture = ImageTexture.CreateFromImage(Image.CreateFromData(sheet.Width, sheet.Height, false, Image.Format.Rgba8, sheet.Pixels)),
                    MouseFilter = MouseFilterEnum.Ignore,
                    Position = new Vector2(LogoLeft + part * sheet.Width, LogoTop),
                    Size = new Vector2(sheet.Width, sheet.Height),
                });
            }
            Image legal = Image.CreateFromData(attract![0].Width, attract[0].Height, false, Image.Format.Rgba8, attract[0].Pixels);
            // Picture 0 keeps each 512-wide line as two 256-wide halves, 48 rows apart.
            AddAttractLine(_titlePicture, legal, 128, 176, 24, new Vector2(64, LegalTop));
            AddAttractLine(_titlePicture, legal, 152, 200, 24, new Vector2(64, LegalTop + 24));
            HasLegalBanner = true;
            // "PUSH START button" is Picture 0's row 224, drawn centred under the logo.
            var push = Image.CreateEmpty(legal.GetWidth(), 24, false, Image.Format.Rgba8);
            push.BlitRect(legal, new Rect2I(0, 224, legal.GetWidth(), 24), Vector2I.Zero);
            _pushStart = new TextureRect
            {
                Texture = ImageTexture.CreateFromImage(push),
                MouseFilter = MouseFilterEnum.Ignore,
                Position = new Vector2(192, 320),
                Size = new Vector2(legal.GetWidth(), 24),
                Visible = false,
            };
            _titlePicture.AddChild(_pushStart);
            // The boot's card: "Sony Computer Entertainment America" / "Presents", Picture 0's rows 0/64 and 32/96.
            _presents = new Control { Size = ScreenSize, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            AddAttractLine(_presents, legal, 0, 64, 32, new Vector2(64, 192));
            AddAttractLine(_presents, legal, 32, 96, 32, new Vector2(64, 224));
            picture.AddChild(_presents);
            if (attract.Count > MediaVisionPicture && attract[MediaVisionPicture].Sheet.Length == MediaVisionWidth * 2 * MediaVisionHalf)
            {
                Image card = Image.CreateFromData(MediaVisionWidth, 2 * MediaVisionHalf, false, Image.Format.Rgba8, attract[MediaVisionPicture].Pixels);
                _mediaVision = new Control
                {
                    Position = MediaVisionAt,
                    Size = new Vector2(MediaVisionWidth, MediaVisionHalf),
                    PivotOffset = new Vector2(0, MediaVisionHalf),
                    Visible = false,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                _mediaVision.AddChild(new TextureRect
                {
                    Texture = ImageTexture.CreateFromImage(card.GetRegion(new Rect2I(0, 0, MediaVisionWidth, MediaVisionHalf))),
                    MouseFilter = MouseFilterEnum.Ignore,
                });
                _mediaVisionArc = new Control { ClipContents = true, Size = new Vector2(0, MediaVisionHalf), MouseFilter = MouseFilterEnum.Ignore };
                _mediaVisionArc.AddChild(new TextureRect
                {
                    Texture = ImageTexture.CreateFromImage(card.GetRegion(new Rect2I(0, MediaVisionHalf, MediaVisionWidth, MediaVisionHalf))),
                    MouseFilter = MouseFilterEnum.Ignore,
                });
                _mediaVision.AddChild(_mediaVisionArc);
                picture.AddChild(_mediaVision);
            }
        }
        else
        {
            // The logo the executable's PS2X block defines, for an installation without the attract stage's pictures.
            _titlePicture.AddChild(new ColorRect { AnchorRight = 1, AnchorBottom = 1, Material = BackgroundMaterial(title.BootLogo) });
            var lines = title.BootLogo.Lines;
            for (int line = 0; line < lines.Count; line++)
            {
                var label = new Label
                {
                    Text = lines[line],
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    AnchorRight = 1,
                    OffsetBottom = 96 + line * 52,
                    OffsetTop = 48 + line * 52,
                    Modulate = Colors.White,
                    Material = TitleMaterial(title.BootLogo),
                };
                label.AddThemeFontSizeOverride("font_size", line == 0 ? 44 : 30);
                _titlePicture.AddChild(label);
            }
        }

        // The window after Start, as the retail longplay shows it: a "Load" tab over a row of choices, the two Memory
        // Cards with 15 files each, and a pane that describes the chosen file. The words are the executable's own.
        FontFile? retailFont = _content.CreateGodotFont(WindowFace);
        // `SLOT 1` and the file numbers are in the bold slab-serif face of SYS/SYS.BIN, as the longplay shows them
        FontFile? boldFont = _content.CreateBoldFont();
        _menu = new Control { Size = ScreenSize, MouseFilter = MouseFilterEnum.Ignore };
        picture.AddChild(_menu);
        var words = _content.Executable?.Words;
        string loadWord = title.Items[0].Label;
        string noSaveWord = words?.Require("No Wild Arms 3 save data detected.") ?? "";

        // the tab, assembled from SYS/SYS.BIN block 2 (64,0 64x32 in CLUT 8 second half) with exact retail bevel & slant
        ImageTexture? retailTabTex = _content.LoadSysPicture(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, Wild3SysArchive.WindowTabRect, Wild3SysArchive.WindowChromeClut, true);
        if (retailTabTex is not null)
        {
            _menu.AddChild(new TextureRect
            {
                Name = "RetailLoadTab",
                Texture = retailTabTex,
                Position = new Vector2(8, 19),
                Size = new Vector2(86, 28),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        }
        else
        {
            var tab = new Polygon2D
            {
                Polygon = [new(10, 47), new(10, 24), new(14, 20), new(68, 20), new(90, 44), new(90, 47)],
                Color = WindowEdge,
            };
            _menu.AddChild(tab);
        }
        _menu.AddChild(WindowLabel(loadWord, retailFont, new Vector2(16, 29), WindowLight));
        // the window's frame behind its panels: a light outline, and light tan between the panels
        var windowFrame = new Panel { Position = new Vector2(8, 45), Size = new Vector2(624, 358), MouseFilter = MouseFilterEnum.Ignore };
        windowFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = WindowGap,
            BorderColor = WindowLight,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        });
        _menu.AddChild(windowFrame);
        AddWindowPanel(_menu, new Rect2(10, 47, 620, 36));
        AddWindowPanel(_menu, new Rect2(10, 87, 620, 196));
        AddWindowPanel(_menu, new Rect2(10, 285, 620, 116));

        _labels = new Label[title.Items.Count];
        float tabX = 26;
        for (int index = 0; index < title.Items.Count; index++)
        {
            _labels[index] = WindowLabel(title.Items[index].Label, retailFont, new Vector2(tabX, 58), WindowInk);
            _menu.AddChild(_labels[index]);
            tabX += _labels[index].GetMinimumSize().X + 26;
        }
        _menuCursor = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        _menuCursor.AddThemeStyleboxOverride("panel", CursorStyle());
        // the box's dark shadow under its bottom and right edges, as the longplay shows it
        _menuCursor.AddChild(new ColorRect { Color = WindowEdge, AnchorTop = 1, AnchorBottom = 1, AnchorRight = 1, OffsetLeft = 2, OffsetRight = 2, OffsetBottom = 2, MouseFilter = MouseFilterEnum.Ignore });
        _menuCursor.AddChild(new ColorRect { Color = WindowEdge, AnchorLeft = 1, AnchorRight = 1, AnchorBottom = 1, OffsetTop = 2, OffsetRight = 2, MouseFilter = MouseFilterEnum.Ignore });
        _menu.AddChild(_menuCursor);

        // the files show while the cursor is on them; on the choices the cards show only their names
        _files = new Control { Size = ScreenSize, MouseFilter = MouseFilterEnum.Ignore };
        _menu.AddChild(_files);
        for (int card = 0; card < RetailContent.SaveCardCount; card++)
        {
            float top = CardTop + card * CardStep;
            _menu.AddChild(WindowLabel($"SLOT {card + 1}", boldFont ?? retailFont, new Vector2(24, top + 2), SlotInk));
            _cardNotes[card] = WindowLabel(noSaveWord, retailFont, new Vector2(120, top), WindowInk);
            _files.AddChild(_cardNotes[card]);
            for (int file = 0; file < RetailContent.SaveFilesPerCard; file++)
            {
                float left = FileLeft + file * FileStep;
                _fileIcons[card * RetailContent.SaveFilesPerCard + file] = AddFileIcon(_files, new Vector2(left + 6, top + 26));
                var number = WindowLabel($"{file + 1:D2}", boldFont ?? retailFont, new Vector2(left, top + 64), WindowInk);
                number.Size = new Vector2(FileStep - 4, 24);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                _files.AddChild(number);
            }
            _files.AddChild(new Polygon2D
            {
                Polygon = [new(622, top + 34), new(630, top + 41), new(622, top + 48)],
                Color = new Color(0.20f, 0.55f, 0.22f),
            });
        }
        _fileCursor = new Panel { MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(FileStep, 62) };
        _fileCursor.AddThemeStyleboxOverride("panel", CursorStyle());
        _files.AddChild(_fileCursor);

        FontFile? slotFont = _content.CreateGodotFont(Wild3FontFace.Compact16);
        _slotLabel = WindowLabel("", slotFont, new Vector2(26, 300), WindowInk);
        _slotLabel.AddThemeFontSizeOverride("font_size", 16);
        _slotLabel.Size = new Vector2(590, 90);
        _menu.AddChild(_slotLabel);

        // New Game asks first, as the retail window does: the window dims behind "Start a new game?", YES over NO,
        // with the cursor on NO
        _newGameQuestion = new Control { Size = ScreenSize, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _newGameQuestion.AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.55f), Size = ScreenSize, MouseFilter = MouseFilterEnum.Ignore });
        _newGameQuestion.AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.7f), Position = new Vector2(112, 130), Size = new Vector2(432, 134), MouseFilter = MouseFilterEnum.Ignore });
        AddWindowPanel(_newGameQuestion, new Rect2(104, 122, 432, 134));
        var question = WindowLabel(words?.Require("Start a new game?") ?? "", retailFont, new Vector2(104, 146), WindowInk);
        question.Size = new Vector2(432, 24);
        question.HorizontalAlignment = HorizontalAlignment.Center;
        _newGameQuestion.AddChild(question);
        for (int answer = 0; answer < 2; answer++)
        {
            var line = WindowLabel(words?.Require(answer == 0 ? "YES" : "NO") ?? "", retailFont, new Vector2(104, 196 + answer * 22), WindowInk);
            line.Size = new Vector2(432, 22);
            line.HorizontalAlignment = HorizontalAlignment.Center;
            _newGameQuestion.AddChild(line);
        }
        _answerCursor = new Panel { MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(48, 22) };
        _answerCursor.AddThemeStyleboxOverride("panel", CursorStyle());
        _newGameQuestion.AddChild(_answerCursor);
        _menu.AddChild(_newGameQuestion);

        if (retailTabTex is not null)
        {
            _savePanelTab = new TextureRect
            {
                Name = "RetailSaveOverlayTab",
                Texture = retailTabTex,
                Position = new Vector2(36, 26),
                Size = new Vector2(104, 28),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Visible = false,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            picture.AddChild(_savePanelTab);
            _savePanelTabLabel = WindowLabel("Save", retailFont, new Vector2(44, 34), WindowLight);
            _savePanelTabLabel.Visible = false;
            picture.AddChild(_savePanelTabLabel);
        }
        _savePanel = new PanelContainer
        {
            Name = "RetailSaveOverlayPanel",
            Visible = false,
            OffsetLeft = 36,
            OffsetTop = 52,
            OffsetRight = 604,
            OffsetBottom = 418,
        };
        _savePanel.AddThemeStyleboxOverride("panel", CreateFrameStyle(
            WindowTan,
            WindowEdge,
            cornerRadius: 2, marginH: 14, marginV: 10));
        var saveVBox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        saveVBox.AddThemeConstantOverride("separation", 6);
        _prologueStrip = new HBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 64) };
        _prologueStrip.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < 4; i++)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", CreateFrameStyle(
                WindowStripe,
                WindowEdge,
                cornerRadius: 2, marginH: 4, marginV: 4));
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 5);
            var tex = new TextureRect
            {
                CustomMinimumSize = new Vector2(46, 46),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            };
            var lbl = new Label { VerticalAlignment = VerticalAlignment.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (slotFont is not null) lbl.AddThemeFontOverride("font", slotFont);
            lbl.AddThemeFontSizeOverride("font_size", 13);
            row.AddChild(tex);
            row.AddChild(lbl);
            card.AddChild(row);
            _prologueStrip.AddChild(card);
            _prologueCards[i] = card;
            _prologuePortraits[i] = tex;
            _prologueCardLabels[i] = lbl;
        }
        saveVBox.AddChild(_prologueStrip);
        _savePanelLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        if (slotFont is not null) _savePanelLabel.AddThemeFontOverride("font", slotFont);
        _savePanelLabel.AddThemeFontSizeOverride("font_size", 15);
        _savePanelLabel.AddThemeColorOverride("font_color", WindowInk);
        saveVBox.AddChild(_savePanelLabel);
        var saveBtnStrip = new HBoxContainer { Name = "RetailSaveButtonStrip", Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
        saveBtnStrip.AddThemeConstantOverride("separation", 8);
        foreach ((Wild3ButtonPrompt btn, string cap) in new[] { (Wild3ButtonPrompt.Circle, "Confirm"), (Wild3ButtonPrompt.Cross, "Back") })
        {
            if (_content.LoadButtonPromptTexture(btn) is { } btnTex)
            {
                saveBtnStrip.AddChild(new TextureRect { Texture = btnTex, CustomMinimumSize = new Vector2(36, 15), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore });
                var capLbl = WindowLabel(cap, slotFont ?? retailFont, Vector2.Zero, SlotInk);
                capLbl.AddThemeFontSizeOverride("font_size", 13);
                saveBtnStrip.AddChild(capLbl);
            }
        }
        saveVBox.AddChild(saveBtnStrip);
        _savePanel.AddChild(saveVBox);
        picture.AddChild(_savePanel);
        Highlight();

    }

    /// <summary>The background's shader: the four colours the disc names, blended across the picture.</summary>
    /// <summary>
    /// Draws one 512-wide line of an attract picture that the disc stores as two 256-wide halves: the left half's
    /// rows start at <paramref name="leftRow"/>, the right half's at <paramref name="rightRow"/>.
    /// </summary>
    private static void AddAttractLine(Node parent, Image sheet, int leftRow, int rightRow, int height, Vector2 at)
    {
        int half = sheet.GetWidth();
        var line = Image.CreateEmpty(half * 2, height, false, Image.Format.Rgba8);
        line.BlitRect(sheet, new Rect2I(0, leftRow, half, height), Vector2I.Zero);
        line.BlitRect(sheet, new Rect2I(0, rightRow, half, height), new Vector2I(half, 0));
        parent.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(line),
            MouseFilter = MouseFilterEnum.Ignore,
            Position = at,
            Size = new Vector2(half * 2, height),
        });
    }

    private static ShaderMaterial BackgroundMaterial(BootLogo logo)
    {
        var shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                uniform vec4 top_left : source_color;
                uniform vec4 top_right : source_color;
                uniform vec4 bottom_left : source_color;
                uniform vec4 bottom_right : source_color;

                void fragment() {
                    vec4 top = mix(top_left, top_right, UV.x);
                    vec4 bottom = mix(bottom_left, bottom_right, UV.x);
                    COLOR = mix(top, bottom, UV.y);
                }
                """,
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("top_left", BackgroundColour(logo.BackgroundColours[0]));
        material.SetShaderParameter("top_right", BackgroundColour(logo.BackgroundColours[1]));
        material.SetShaderParameter("bottom_left", BackgroundColour(logo.BackgroundColours[2]));
        material.SetShaderParameter("bottom_right", BackgroundColour(logo.BackgroundColours[3]));
        return material;
    }

    /// <summary>
    /// The title's shader: the letters are lit by the disc's three lights and its ambient light. The face of the
    /// letters is tilted, so the light falls on them evenly from the top down, the way the disc's own shaded lettering
    /// does.
    /// </summary>
    private static ShaderMaterial TitleMaterial(BootLogo logo)
    {
        var shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                uniform vec4 ambient : source_color;
                uniform vec4 light0 : source_color;
                uniform vec4 light1 : source_color;
                uniform vec4 light2 : source_color;
                uniform vec3 dir0;
                uniform vec3 dir1;
                uniform vec3 dir2;

                void fragment() {
                    float ink = texture(TEXTURE, UV).a;
                    if (ink < 0.01) discard;
                    vec3 normal = normalize(vec3(0.0, 1.0 - 2.0 * UV.y, 1.0));
                    vec3 colour = ambient.rgb;
                    colour += light0.rgb * max(dot(normal, normalize(dir0)), 0.0);
                    colour += light1.rgb * max(dot(normal, normalize(dir1)), 0.0);
                    colour += light2.rgb * max(dot(normal, normalize(dir2)), 0.0);
                    COLOR = vec4(colour, ink);
                }
                """,
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("ambient", LightColour(logo.Ambient));
        for (int index = 0; index < BootLogo.LightCount; index++)
        {
            material.SetShaderParameter($"light{index}", LightColour(logo.LightColours[index]));
            var direction = logo.LightDirections[index];
            material.SetShaderParameter($"dir{index}", new Vector3(direction.X, direction.Y, direction.Z));
        }
        return material;
    }

    /// <summary>
    /// A colour of the disc's lights, in the range the disc gives them: the block's lights and its alpha run from 0 to
    /// 64, and its background colours from 0 to 255.
    /// </summary>
    private static Color LightColour(TitleColour colour) =>
        new(colour.R / 64f, colour.G / 64f, colour.B / 64f);

    /// <summary>A colour of the disc's background, in the range the disc gives them.</summary>
    private static Color BackgroundColour(TitleColour colour) =>
        new(colour.R / 255f, colour.G / 255f, colour.B / 255f);

    /// <summary>Paints the selection: the box on the chosen choice or file, the cards' notes and the file's description.</summary>
    private void Highlight()
    {
        if (_content.TitleScreen is null || _menuCursor is null || _fileCursor is null) return;
        Label chosen = _labels[_selected];
        _menuCursor.Position = chosen.Position + new Vector2(-2, -2);
        _menuCursor.Size = new Vector2(chosen.GetMinimumSize().X + 10, 21);
        _menuCursor.Visible = true;
        int card = SelectedSaveSlot / RetailContent.SaveFilesPerCard, file = SelectedSaveSlot % RetailContent.SaveFilesPerCard;
        _fileCursor.Position = new Vector2(FileLeft + file * FileStep - 2, CardTop + card * CardStep + 22);
        bool onLoad = title(_selected) == Wild3Title.Item.Load;
        _fileCursor.Visible = ChoosingFile;
        _files.Visible = ChoosingFile;
        if (_answerCursor is not null) _answerCursor.Position = new Vector2(296, AnswerYes ? 196 : 218);
        for (int c = 0; c < RetailContent.SaveCardCount; c++)
        {
            bool any = false;
            for (int f = 0; f < RetailContent.SaveFilesPerCard && !any; f++) any = _content.HasSaveInSlot(c * RetailContent.SaveFilesPerCard + f);
            _cardNotes[c].Visible = !any;
        }
        for (int slot = 0; slot < _fileIcons.Length; slot++)
            _fileIcons[slot].Modulate = _content.HasSaveInSlot(slot) ? Colors.White : new Color(1, 1, 1, 0.92f);
        if (_slotLabel is not null)
        {
            if (!ChoosingFile) _slotLabel.Text = "";
            else if (_content.ReadSaveSlotSummary(SelectedSaveSlot) is { } sum)
            {
                string chapter = sum.Chapter == 0 ? "Prologue" : $"Chapter {sum.Chapter}";
                var time = TimeSpan.FromSeconds(Math.Max(0, sum.PlayTimeSeconds));
                _slotLabel.Text = $"{sum.LeaderName}  Lv {sum.LeaderLevel}   {chapter}\n"
                    + $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}   {sum.Gella} Gella";
            }
            else _slotLabel.Text = "";
        }

        Wild3Title.Item title(int index) => _content.TitleScreen!.Items[index].Id;
    }

    /// <summary>One line of the Load window, in the retail font.</summary>
    private static Label WindowLabel(string text, FontFile? font, Vector2 at, Color ink)
    {
        var label = new Label { Text = text, Position = at, MouseFilter = MouseFilterEnum.Ignore };
        if (font is not null) label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", FontSize);
        label.AddThemeColorOverride("font_color", ink);
        return label;
    }

    /// <summary>One of the Load window's tan panels: a dark edge, a dark band along its top and fine dark stripes.</summary>
    private static void AddWindowPanel(Control parent, Rect2 at)
    {
        var stripes = Image.CreateEmpty(1, 4, false, Image.Format.Rgba8);
        for (int row = 0; row < 4; row++) stripes.SetPixel(0, row, row < 2 ? WindowTan : WindowStripe);
        var panel = new Panel { Position = at.Position, Size = at.Size, MouseFilter = MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = WindowTan,
            BorderColor = WindowEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        parent.AddChild(panel);
        panel.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(stripes),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3, 7),
            Size = at.Size - new Vector2(6, 10),
            MouseFilter = MouseFilterEnum.Ignore,
        });
        panel.AddChild(new ColorRect { Color = WindowEdge, Position = new Vector2(2, 2), Size = new Vector2(at.Size.X - 4, 4), MouseFilter = MouseFilterEnum.Ignore });
        // the dotted dark line the longplay shows just inside a panel's left and bottom edges
        var across = Image.CreateEmpty(4, 1, false, Image.Format.Rgba8);
        var down = Image.CreateEmpty(1, 4, false, Image.Format.Rgba8);
        for (int dot = 0; dot < 2; dot++) { across.SetPixel(dot, 0, WindowEdge); down.SetPixel(0, dot, WindowEdge); }
        panel.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(across),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3, at.Size.Y - 4),
            Size = new Vector2(at.Size.X - 6, 1),
            MouseFilter = MouseFilterEnum.Ignore,
        });
        panel.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(down),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3, 7),
            Size = new Vector2(1, at.Size.Y - 11),
            MouseFilter = MouseFilterEnum.Ignore,
        });
    }

    /// <summary>A file on a Memory Card: the retail window draws each as a red book with a gold label.</summary>
    private static Control AddFileIcon(Control parent, Vector2 at)
    {
        var icon = new Control { Position = at, Size = new Vector2(26, 30), MouseFilter = MouseFilterEnum.Ignore };
        icon.AddChild(new ColorRect { Color = new Color(0.16f, 0.07f, 0.02f, 0.75f), Position = new Vector2(4, 4), Size = new Vector2(22, 26) });
        icon.AddChild(new ColorRect { Color = new Color(0.28f, 0.02f, 0.01f), Position = new Vector2(0, 0), Size = new Vector2(22, 26) });
        icon.AddChild(new ColorRect { Color = new Color(0.36f, 0.04f, 0.03f), Position = new Vector2(3, 1), Size = new Vector2(18, 23) });
        icon.AddChild(new ColorRect { Color = new Color(0.48f, 0.10f, 0.10f), Position = new Vector2(3, 18), Size = new Vector2(18, 2) });
        icon.AddChild(new ColorRect { Color = new Color(0.78f, 0.55f, 0.20f), Position = new Vector2(7, 4), Size = new Vector2(10, 7) });
        parent.AddChild(icon);
        return icon;
    }

    /// <summary>The Load window's selection box: a light frame with a faint fill.</summary>
    private static StyleBoxFlat CursorStyle() => new()
    {
        BgColor = new Color(1, 1, 1, 0.08f),
        BorderColor = CursorLight,
        BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
    };

    public override void _Process(double delta)
    {
        if (_menu is not null) _menu.Visible = !AwaitingStart && !LeavingLogo && !_settings.Visible && !SaveManagerOpen && !SoundTestOpen && !PrologueSelectOpen;
        if (_settings.Visible || SaveManagerOpen || SoundTestOpen || PrologueSelectOpen) return;
        if (LeavingLogo)
        {
            // one step a frame, as the console counts it
            _startFrames++;
            if (_titlePicture is not null)
            {
                _titlePicture.Modulate = new Color(1, 1, 1, Math.Max(0f, 1f - _startFrames / (float)LogoFadeFrames));
                _titlePicture.Visible = _startFrames < LogoFadeFrames;
            }
            if (_startFrames >= LogoFadeFrames + MenuDelayFrames)
            {
                // the window opens with the cursor on SLOT 1's first file
                _startFrames = -1;
                _selected = 0;
                SelectedSaveSlot = 0;
                ChoosingFile = true;
                Highlight();
            }
            return;
        }
        if (Movie is { } movie)
        {
            // the movie plays over the title, and the title takes the player back when it is over
            if (!movie.Finished) return;
            FinishActiveMovie();
            return;
        }
        if (ShowingBootCards)
        {
            StepBootCards();
            return;
        }
        if (AwaitingStart)
        {
            if (_introFrames >= 0 && _introFrames <= IntroFrames) StepIntro();
            else if (_pushStart is not null)
            {
                _pushStart.Visible = _blinkFrames / BlinkFrames % 2 == 0;
                _blinkFrames++;
            }
            _idleSeconds += (float)delta;
            if (_idleSeconds >= IdleAttractSeconds)
            {
                _idleSeconds = 0f;
                if (File.Exists(_content.OpeningMovie)) StartOpeningMovie();
            }
            return;
        }
        int count = _labels.Length;
        if (count == 0) return;
        if (_moveBack || _moveNext || _moveUp || _moveDown || _confirm) _idleSeconds = 0f;
        if (AskingNewGame)
        {
            if ((_moveUp && !AnswerYes) || (_moveDown && AnswerYes))
            {
                AnswerYes = !AnswerYes;
                Highlight();
                PlayTitleUiSfx(Wild3Executable.UiCursorSfxId);
            }
        }
        else if (ChoosingFile && _moveUp && SelectedSaveSlot < RetailContent.SaveFilesPerCard)
        {
            // up from SLOT 1 goes back to the choices
            ChoosingFile = false;
            Highlight();
            PlayTitleUiSfx(Wild3Executable.UiCursorSfxId);
        }
        else if (!ChoosingFile && _moveDown && _content.TitleScreen!.Items[_selected].Id == Wild3Title.Item.Load)
        {
            ChoosingFile = true;
            Highlight();
            PlayTitleUiSfx(Wild3Executable.UiCursorSfxId);
        }
        else if (ChoosingFile)
        {
            // left and right along a card's 15 files, up and down between the two cards
            int card = SelectedSaveSlot / RetailContent.SaveFilesPerCard, file = SelectedSaveSlot % RetailContent.SaveFilesPerCard;
            int toFile = Math.Clamp(file + (_moveNext ? 1 : 0) - (_moveBack ? 1 : 0), 0, RetailContent.SaveFilesPerCard - 1);
            int toCard = Math.Clamp(card + (_moveDown ? 1 : 0) - (_moveUp ? 1 : 0), 0, RetailContent.SaveCardCount - 1);
            int to = toCard * RetailContent.SaveFilesPerCard + toFile;
            if (to != SelectedSaveSlot)
            {
                SelectedSaveSlot = to;
                Highlight();
                PlayTitleUiSfx(Wild3Executable.UiCursorSfxId);
            }
        }
        else if (_moveBack && _selected > 0)
        {
            _selected--;
            Highlight();
            PlayTitleUiSfx(Wild3Executable.UiCursorSfxId);
        }
        else if (_moveNext && _selected < count - 1)
        {
            _selected++;
            Highlight();
            PlayTitleUiSfx(Wild3Executable.UiCursorSfxId);
        }
        _moveBack = _moveNext = _moveUp = _moveDown = false;
        if (!_confirm)
        {
            _idleSeconds += (float)delta;
            if (_idleSeconds >= IdleAttractSeconds)
            {
                _idleSeconds = 0f;
                if (File.Exists(_content.OpeningMovie))
                    StartOpeningMovie();
            }
            return;
        }
        _confirm = false;
        PlayTitleUiSfx(Wild3Executable.UiConfirmSfxId);
        if (_content.TitleScreen is not { } title) return;
        var item = title.Items[_selected];
        if (item.Id == Wild3Title.Item.Settings)
        {
            _settings.Open();
            return;
        }
        if (AskingNewGame)
        {
            _newGameQuestion!.Visible = false;
            if (AnswerYes) StartNewGame();
            return;
        }
        if (item.Id == Wild3Title.Item.NewGame)
        {
            // YES goes straight to the opening stage; the movie belongs to the boot, not to New Game
            AnswerYes = false;
            _newGameQuestion!.Visible = true;
            Highlight();
            return;
        }
        if (item.Id == Wild3Title.Item.Load)
        {
            // the first press moves onto the files; the next loads the chosen one
            if (!ChoosingFile)
            {
                ChoosingFile = true;
                Highlight();
                return;
            }
            if (!_content.LoadCampaign(SelectedSaveSlot))
            {
                PlayTitleUiSfx(Wild3Executable.UiErrorSfxId);
                return;
            }
            // SCUS_972.03 0x0028E234..0x0028E24C: Memory Card Load success plays retail SYS[12] SFX 0x800A (RecoverySaveSfxId).
            PlayTitleUiSfx(Wild3Executable.RecoverySaveSfxId);
            _audio?.StopMusic();
            _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
            return;
        }
        _notice.Text = $"{item.Label} is not available yet.";
        _notice.Visible = true;
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsPressed() || input.IsEcho()) return;
        if (_settings.Visible) return;
        if (Movie is not null)
        {
            if (input.IsActionPressed("ps_start") || input is InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Escape })
            {
                FinishActiveMovie();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (PrologueSelectOpen)
        {
            if (input.IsActionPressed("ps_up")) { SelectPrologueIndex(-1); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_down")) { SelectPrologueIndex(1); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_circle") || input.IsActionPressed("ps_start")) { PlayTitleUiSfx(Wild3Executable.UiConfirmSfxId); ConfirmPrologueSelection(); }
            else if (input.IsActionPressed("ps_cross")) { ClosePrologueSelect(); PlayTitleUiSfx(Wild3Executable.UiCancelSfxId); }
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (SoundTestOpen)
        {
            if (input.IsActionPressed("ps_left")) { _soundTestCursor = (_soundTestCursor - 1 + Wild3BgmArchive.TrackCount) % Wild3BgmArchive.TrackCount; RefreshSoundTest(); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_right")) { _soundTestCursor = (_soundTestCursor + 1) % Wild3BgmArchive.TrackCount; RefreshSoundTest(); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_up")) { CycleTheaterMovie(-1); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_down")) { CycleTheaterMovie(1); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_square")) { PlaySelectedTheaterMovie(); }
            else if (input.IsActionPressed("ps_circle") || input.IsActionPressed("ps_start")) { PlaySoundTestTrack(_soundTestCursor); RefreshSoundTest(); }
            else if (input.IsActionPressed("ps_l1")) { Wild3ExUnlock ul = UnlockNextExFileExtra(); PlayTitleUiSfx(ul != Wild3ExUnlock.None ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId); }
            else if (input is InputEventKey { Pressed: true, Keycode: Key.M }) { ToggleAudioMute(); RefreshSoundTest(); }
            else if (input.IsActionPressed("ps_cross") || input.IsActionPressed("ps_select")) { CloseSoundTest(); PlayTitleUiSfx(Wild3Executable.UiCancelSfxId); }
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (SaveManagerOpen)
        {
            if (input.IsActionPressed("ps_up")) { CycleSaveSlot(-1); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_down")) { CycleSaveSlot(1); PlayTitleUiSfx(Wild3Executable.UiCursorSfxId); }
            else if (input.IsActionPressed("ps_l1"))
            {
                StartNewGameExFromSelectedSlot();
            }
            else if (input.IsActionPressed("ps_square"))
            {
                bool copied = CopySelectedSaveSlot();
                PlayTitleUiSfx(copied ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
            }
            else if (input.IsActionPressed("ps_triangle"))
            {
                bool deleted = DeleteSelectedSaveSlot();
                PlayTitleUiSfx(deleted ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
            }
            else if (input.IsActionPressed("ps_circle") || input.IsActionPressed("ps_start"))
            {
                if (_content.LoadCampaign(SelectedSaveSlot))
                {
                    PlayTitleUiSfx(Wild3Executable.UiConfirmSfxId);
                    CloseSaveManager();
                    _audio?.StopMusic();
                    _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
                }
                else
                {
                    _content.SaveCampaign(SelectedSaveSlot);
                    _notice.Text = $"Saved campaign to Slot {SelectedSaveSlot + 1}.";
                    _notice.Visible = true;
                    RefreshSaveManager();
                    PlayTitleUiSfx(Wild3Executable.UiConfirmSfxId);
                }
            }
            else if (input.IsActionPressed("ps_cross"))
            {
                CloseSaveManager();
                PlayTitleUiSfx(Wild3Executable.UiCancelSfxId);
            }
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (ShowingBootCards)
        {
            if (input.IsActionPressed("ps_start") || input.IsActionPressed("ps_circle")
                || input is InputEventKey { Keycode: Key.Enter or Key.KpEnter })
            {
                _bootCardFrames = -1;
                if (_presents is not null) _presents.Visible = false;
                if (_mediaVision is not null) _mediaVision.Visible = false;
                BeginIntro();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (AwaitingStart || LeavingLogo)
        {
            if (AwaitingStart && (input.IsActionPressed("ps_start") || input.IsActionPressed("ps_circle")
                || input is InputEventKey { Keycode: Key.Enter or Key.KpEnter }))
            {
                PressStart();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (input.IsActionPressed("ps_up")) _moveUp = true;
        else if (input.IsActionPressed("ps_down")) _moveDown = true;
        else if (input.IsActionPressed("ps_left")) _moveBack = true;
        else if (input.IsActionPressed("ps_right")) _moveNext = true;
        else if (AskingNewGame && input.IsActionPressed("ps_cross")) { _newGameQuestion!.Visible = false; PlayTitleUiSfx(Wild3Executable.UiCancelSfxId); }
        else if (ChoosingFile && input.IsActionPressed("ps_cross")) { ChoosingFile = false; Highlight(); PlayTitleUiSfx(Wild3Executable.UiCancelSfxId); }
        else if (ChoosingFile && input.IsActionPressed("ps_triangle")) { OpenSaveManager(); PlayTitleUiSfx(Wild3Executable.UiWindowOpenSfxId); }
        else if (input is InputEventKey { Pressed: true, Keycode: Key.M }) { ToggleAudioMute(); }
        else if (input.IsActionPressed("ps_select")) { OpenSoundTest(); PlayTitleUiSfx(Wild3Executable.UiWindowOpenSfxId); }
        else if (input.IsActionPressed("ps_start") || input.IsActionPressed("ps_circle")) _confirm = true;
        else return;
        GetViewport().SetInputAsHandled();
    }

    private static readonly Color[] DrifterAccents =
    [
        new(0.95f, 0.42f, 0.52f), new(0.96f, 0.72f, 0.28f),
        new(0.45f, 0.72f, 0.96f), new(0.38f, 0.88f, 0.62f),
    ];
    private static readonly string[] DrifterShortNames = ["Virginia", "Jet", "Clive", "Gallows"];

    private static StyleBoxFlat CreateFrameStyle(
        Color bg, Color border, int cornerRadius = 0, int marginH = 0, int marginV = 0) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 2,
        BorderWidthTop = 2,
        BorderWidthRight = 2,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = cornerRadius,
        CornerRadiusTopRight = cornerRadius,
        CornerRadiusBottomLeft = cornerRadius,
        CornerRadiusBottomRight = cornerRadius,
        ContentMarginLeft = marginH,
        ContentMarginRight = marginH,
        ContentMarginTop = marginV,
        ContentMarginBottom = marginV,
    };

    /// <summary>Start on the title: the logo begins to fade, and the menu window follows it.</summary>
    public void PressStart()
    {
        if (!AwaitingStart) return;
        AwaitingStart = false;
        _idleSeconds = 0f;
        _startFrames = 0;
        _introFrames = IntroFrames + 1;
        if (_logo is not null) _logo.Scale = Vector2.One;
        PlayTitleUiSfx(Wild3Executable.UiConfirmSfxId);
    }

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

    /// <summary>Stops and frees the active movie player cleanly before teardown so audio streams release without leaking.</summary>
    public void StopActiveMovie()
    {
        if (Movie is not { } movie) return;
        ReleaseMovieAudio(movie);
        movie.QueueFree();
        Movie = null;
    }

    private void FinishActiveMovie()
    {
        if (Movie is { } movie)
        {
            ReleaseMovieAudio(movie);
            movie.QueueFree();
            Movie = null;
        }
        if (_bootSequence)
        {
            _bootSequence = false;
            BeginBootCards();
            return;
        }
        if (_audio is { MusicSuspended: true }) _audio.ResumeMusic();
        else if (_content.LoadBgmTrack(Wild3BgmArchive.TitleTrack, maxSeconds: 0) is { } bgmStream)
        {
            _content.World.UnlockMusicBoxTrack(Wild3BgmArchive.TitleTrack);
            _audio?.PlayMusic(bgmStream, $"bgm:{Wild3BgmArchive.TitleTrack}", _content.EffectiveBgmVolumeLinear);
        }
    }

    private void BeginBootCards()
    {
        _audio?.StopMusic();
        _titlePicture.Visible = false;
        _bootCardFrames = 0;
    }

    /// <summary>One frame of the boot's cards: black, the Presents card in, held and out, the MEDIA.VISION card, then black before the title.</summary>
    private void StepBootCards()
    {
        int frame = _bootCardFrames++;
        int card = frame - BootBlackFrames;
        float alpha = card < 0 ? 0f
            : card < CardFadeFrames ? card / (float)CardFadeFrames
            : card < CardFadeFrames + CardHoldFrames ? 1f
            : Math.Max(0f, 1f - (card - CardFadeFrames - CardHoldFrames) / (float)CardFadeFrames);
        if (_presents is not null)
        {
            _presents.Visible = alpha > 0f;
            _presents.Modulate = new Color(1, 1, 1, alpha);
        }
        int mv = card - 2 * CardFadeFrames - CardHoldFrames;
        if (_mediaVision is not null && _mediaVisionArc is not null)
        {
            _mediaVision.Visible = mv >= 0 && mv < MediaVisionFrames;
            _mediaVision.Scale = new Vector2(1, Math.Clamp((mv + 1) / (float)MediaVisionGrowFrames, 1f / MediaVisionHalf, 1f));
            _mediaVisionArc.Size = new Vector2(Math.Clamp((mv - MediaVisionGrowFrames) * MediaVisionArcStep, 0, MediaVisionWidth), MediaVisionHalf);
            int fade = mv - MediaVisionGrowFrames - MediaVisionArcFrames - MediaVisionHoldFrames;
            _mediaVision.Modulate = new Color(1, 1, 1, fade <= 0 ? 1f : Math.Max(0f, 1f - fade / (float)MediaVisionFadeFrames));
        }
        if (frame < BootBlackFrames + 2 * CardFadeFrames + CardHoldFrames + MediaVisionFrames + CardGapFrames) return;
        _bootCardFrames = -1;
        BeginIntro();
    }

    /// <summary>The title arrives: the logo shrinks into place as it fades in, and the title music starts.</summary>
    private void BeginIntro()
    {
        _titlePicture.Visible = true;
        _introFrames = 0;
        _blinkFrames = 0;
        if (_audio is not null && string.IsNullOrEmpty(_audio.MusicKey) && _content.LoadBgmTrack(Wild3BgmArchive.TitleTrack, maxSeconds: 0) is { } bgmStream)
        {
            _content.World.UnlockMusicBoxTrack(Wild3BgmArchive.TitleTrack);
            _audio.PlayMusic(bgmStream, $"bgm:{Wild3BgmArchive.TitleTrack}", _content.EffectiveBgmVolumeLinear);
        }
        StepIntro();
    }

    private void StepIntro()
    {
        float t = Math.Min(1f, _introFrames / (float)IntroFrames);
        if (_logo is not null) _logo.Scale = Vector2.One * (IntroScale + (1f - IntroScale) * t);
        _titlePicture.Modulate = new Color(1, 1, 1, 0.3f + 0.7f * t);
        _introFrames++;
    }

    /// <summary>
    /// Starts a new game the way the retail New Game does: the D50 New Runaway Express opening with Virginia leading
    /// and the converged party. <paramref name="changeScene"/> false prepares the campaign without leaving the title.
    /// </summary>
    public void StartNewGame(bool changeScene = true)
    {
        _content.PendingContinueAfterGameOver = false;
        _content.World.Clear();
        _content.World.ApplyRetailNewGameInit();
        if (_content.Catalog is { } catalog) _content.World.ConvergeFullParty(catalog);
        _content.World.ActiveLeaderIndex = 0;
        _content.World.StageModule = _content.Interpreter is { } ngInterp ? ngInterp.Stage("d50.bin").Index : -1;
        _content.World.MapSlice = -1;
        if (!changeScene) return;
        _audio?.StopMusic();
        _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
    }

    /// <summary>File name of the retail <c>OPENxx.PSS</c> anime opening currently or most recently started.</summary>
    public string ActiveOpeningMovieFileName { get; private set; } = "OPEN01.PSS";

    /// <summary>
    /// Resolves the retail chapter index (<c>0..7</c>) for the evolving boot/attract opening anime (<c>OPEN01..12.PSS</c>)
    /// by checking active campaign progress and all 30 Memory Card save slots, matching retail PS2 Wild Arms 3.
    /// </summary>
    public int ResolveBootOpeningChapter()
    {
        int best = _content.World.CurrentChapter;
        for (int slot = 0; slot < RetailContent.SaveSlotCount; slot++)
        {
            if (_content.ReadSaveSlotSummary(slot) is { } summary)
                best = Math.Max(best, summary.GameCleared ? RetailContent.OpeningMovieFiles.Length - 1 : summary.Chapter);
        }
        return Math.Clamp(best, 0, RetailContent.OpeningMovieFiles.Length - 1);
    }

    private void StartOpeningMovie()
    {
        string moviePath = _content.ResolveOpeningMovie(ResolveBootOpeningChapter());
        ActiveOpeningMovieFileName = Path.GetFileName(moviePath);
        var player = new MoviePlayer { Name = "Opening Movie" };
        AddChild(player);
        player.Start(PS2Movie.Open(moviePath));
        _audio?.SuspendMusic();
        Movie = player;
    }

    /// <summary>Most recent retail <c>SCUS_972.03 SYS[12]</c> Title UI SFX ID played (<c>0x8001..0x8005</c>).</summary>
    public int LastTitleUiSfxId { get; private set; } = -1;

    private void PlayTitleUiSfx(int retailSfxId)
    {
        LastTitleUiSfxId = retailSfxId;
        AudioStreamWav? clip = _content.ResolveRetailSfxClip(retailSfxId);
        if (clip is null) return;
        _audio?.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
    }

    public override void _ExitTree()
    {
        if (Movie is { } movie) ReleaseMovieAudio(movie);
        if (_audio is { } audio)
        {
            audio.DiscardSuspendedMusic();
            audio.StopMusic();
            for (int ch = 0; ch < 8; ch++) audio.StopSound(ch);
        }
    }
}
