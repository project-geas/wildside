// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Wol.Engine;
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

    private const int MenuRight = 40, MenuTop = 196, MenuStep = 34, FontSize = 22;
    /// <summary>Where the console draws the attract stage's logo and legal lines on its 640x448 picture (measured off a retail longplay).</summary>
    private const int LogoLeft = 0, LogoTop = 28, LegalTop = 392;
    /// <summary>
    /// After Start the console fades the logo out linearly over 120 frames, holds black for 15, then shows the menu window
    /// in a single frame (measured off a retail longplay at 60 frames a second).
    /// </summary>
    public const int LogoFadeFrames = 120, MenuDelayFrames = 15;

    /// <summary>
    /// The boot after the opening movie, measured off a retail longplay at 60 frames a second: 240 frames of black, the
    /// "Sony Computer Entertainment America Presents" card (120 frames in, 180 held, 120 out), then black until the title.
    /// The longplay shows the MEDIA.VISION card in that gap; its picture is not located on the disc yet.
    /// </summary>
    public const int BootBlackFrames = 240, CardFadeFrames = 120, CardHoldFrames = 180, CardGapFrames = 70;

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
    private Control? _logo, _presents;
    private TextureRect? _pushStart;
    private int _startFrames = -1, _bootCardFrames = -1, _introFrames = -1, _blinkFrames;
    private bool _bootSequence;

    /// <summary>True while the boot shows its cards between the opening movie and the title.</summary>
    public bool ShowingBootCards => _bootCardFrames >= 0;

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
    private Label? _menuCursor;
    private PanelContainer? _savePanel;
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
    public int SelectedPrologue { get; private set; }

    private static readonly (string Drifter, string Subtitle, string Stage, string Gear)[] PrologueChoices =
    [
        ("Virginia Maxwell", "D01 Gob's Hideout", "d01.bin", "Twin Shooters / Tindercrest"),
        ("Jet Enduro",       "D04 Doomed to Obscurity", "d04.bin", "Assault Rifle / Boomerang"),
        ("Clive Winslett",   "D02 Den of Miasma", "d02.bin", "Sniper Rifle / Bombs"),
        ("Gallows Carradine","D03 Fallen Sanctuary", "d03.bin", "Shotgun / Freezer"),
        ("Runaway Express",  "D50 New Runaway Express - Fateful Encounter", "d50.bin", "All 4 Drifters"),
    ];
    private AudioStreamPlayer? _bgmPlayer;
    private AudioStreamPlayer? _sfxPlayer;
    private int _selected;
    private bool _confirm, _moveUp, _moveDown;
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

    /// <summary>Active Memory Card save slot (0..2) used by Save Data Management.</summary>
    public int SelectedSaveSlot { get; private set; }

    /// <summary>Cycles <see cref="SelectedSaveSlot"/> across the 3 Memory Card save slots.</summary>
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
        _savePanel.Visible = true;
        if (_menu is not null) _menu.Visible = false;
        RefreshPrologueSelect();
    }

    public void ClosePrologueSelect()
    {
        _prologueSelectOpen = false;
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
            _bgmPlayer?.Stop();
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
                csb.BorderColor = selCard ? new Color(1.0f, 0.88f, 0.30f) : DrifterAccents[i];
                csb.BgColor = selCard ? new Color(0.12f, 0.16f, 0.34f, 0.96f) : new Color(0.05f, 0.08f, 0.20f, 0.90f);
            }
            if (_prologuePortraits[i].Texture is null && _content.LoadPortraitTile(i % 4) is { } portrait)
                _prologuePortraits[i].Texture = portrait;
            _prologueCardLabels[i].Text = $"{(SelectedPrologue == i ? ">" : "")}{DrifterShortNames[i]}{(cleared ? "*" : "")}";
            _prologueCardLabels[i].Modulate = selCard ? new Color(1.0f, 0.92f, 0.45f) : Colors.White;
        }
        var lines = new List<string>
        {
            $"=== SELECT DRIFTER PROLOGUE (NEW GAME) [{_content.World.CompletedPrologueCount}/4] ===",
            "Choose whose story begins first on Filgaia:",
            "",
        };
        for (int i = 0; i < PrologueChoices.Length; i++)
        {
            var (drifter, sub, stage, gear) = PrologueChoices[i];
            string cursor = i == SelectedPrologue ? ">" : " ";
            string done = i < 4 && (_content.World.CompletedPrologues & (1 << i)) != 0 ? " [CLEAR]" : "";
            lines.Add($"{cursor} {i + 1}. {drifter,-18} [{stage}]{done}");
        }
        var sel = PrologueChoices[Math.Clamp(SelectedPrologue, 0, PrologueChoices.Length - 1)];
        lines.Add("");
        lines.Add($"Story: {sel.Subtitle}");
        lines.Add($"Gear:  {sel.Gear}");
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
        _savePanel.Visible = true;
        if (_menu is not null) _menu.Visible = false;
        RefreshSaveManager();
    }

    /// <summary>Closes the Memory Card Save Data Management overlay.</summary>
    public void CloseSaveManager()
    {
        _soundTestOpen = false;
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
        _prologueSelectOpen = false;
        _savePanel.Visible = true;
        if (_menu is not null) _menu.Visible = false;
        RefreshSoundTest();
    }

    /// <summary>Closes the EX File Sound Test / Jukebox overlay.</summary>
    public void CloseSoundTest()
    {
        _soundTestOpen = false;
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
        _bgmPlayer?.Stop();
        var player = new MoviePlayer { Name = "EX File Theater Movie" };
        player.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(player);
        player.Start(PS2Movie.Open(path));
        Movie = player;
        return true;
    }

    private static string DescribeBgmTrack(int track) => track switch
    {
        1 => "Advanced Wind (Title)",
        3 => "Filgaia Overworld",
        5 => "Galloping Across Filgaia (Horse)",
        6 => "Sandcraft Voyage",
        7 => "Wings of Lombardia",
        10 => "Gunmetal Action (Battle)",
        12 => "Fate Breaker (Boss Battle)",
        15 => "Victory Fanfare",
        _ => $"BGM Archive Track #{track:D3}",
    };

    private static string DescribeTheaterMovie(string file) => Path.GetFileName(file).ToUpperInvariant() switch
    {
        "OPEN01.PSS" => "Opening Anime - Prologue (Ch.1)",
        "OPEN02.PSS" => "Opening Anime - Chapter 2",
        "OPEN03.PSS" => "Opening Anime - Chapter 3",
        "OPEN04.PSS" => "Opening Anime - Chapter 4",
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
            ? $"Unlocked {unlocked}! ({_content.World.UnlockedExCount}/8)"
            : (_content.World.UnlockedExCount >= 8 ? "All 8 EX File extras unlocked!" : "Need 1 EX File Key to unlock.");
        RefreshSoundTest();
        return unlocked;
    }

    private void RefreshSoundTest()
    {
        if (_savePanelLabel is null || _content is null) return;
        double dur = _content.GetBgmTrackDuration(_soundTestCursor);
        string playing = CurrentSoundTestTrack >= 0 ? $"#{CurrentSoundTestTrack:D3}" : "#001";
        string mute = _content.AudioMuted ? "MUTED" : "ON";
        var lines = new List<string>
        {
            $"=== EX FILE SOUND TEST & ANIME THEATER ===   EX Keys: {_content.World.ExFileKeys}",
            $"Unlocked ({_content.World.UnlockedExCount}/8): {_content.World.UnlockedExExtras}",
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
            lines.Add($"{cur} {i + 1,2}. {Path.GetFileName(TheaterMovies[i]),-11} {DescribeTheaterMovie(TheaterMovies[i])}");
        }
        if (_exFileStatus.Length > 0) lines.Add(_exFileStatus);
        lines.Add("----------------------------------------");
        lines.Add("[L/R] BGM [O] Play [U/D] FMV [Sq] Watch [L1] Unlock [M] Mute [X] Back");
        _savePanelLabel.Text = string.Join("\n", lines);
    }

    private void RefreshSaveManager()
    {
        if (_savePanelLabel is null || _content is null) return;
        var lines = new List<string>
        {
            "SAVE DATA MANAGEMENT - MEMORY CARD (PS2)",
            "----------------------------------------",
        };
        Wild3SaveSummary? selectedInfo = null;
        for (int s = 0; s < RetailContent.SaveSlotCount; s++)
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
            lines.Add($"Filgaia: {meter} {sel.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%  Stage #{sel.StageModule:D2}  Bestiary:{sel.DefeatedMonsters}/440  EX:{sel.ExFileKeys}");
        }
        else
        {
            lines.Add($"Selected Slot {SelectedSaveSlot + 1}: Empty Memory Card Block");
            lines.Add("Ready for New Save Data or Slot Copy.");
        }
        if (_saveManagerStatus.Length > 0) lines.Add(_saveManagerStatus);
        lines.Add("----------------------------------------");
        lines.Add("[U/D] Slot  [O] Load  [Sq] Copy  [Tri] Del  [X] Back");
        _savePanelLabel.Text = string.Join("\n", lines);
    }

    /// <summary>Copies the selected Memory Card save slot into the next slot and refreshes the overlay.</summary>
    public bool CopySelectedSaveSlot()
    {
        int dst = (SelectedSaveSlot + 1) % RetailContent.SaveSlotCount;
        bool copied = _content.CopySaveSlot(SelectedSaveSlot, dst);
        _saveManagerStatus = copied
            ? $"Copied Slot {SelectedSaveSlot + 1} -> Slot {dst + 1}."
            : $"Slot {SelectedSaveSlot + 1} is empty - nothing to copy.";
        Highlight();
        if (SaveManagerOpen) RefreshSaveManager();
        return copied;
    }

    /// <summary>Deletes the currently selected Memory Card save slot and refreshes the slot preview.</summary>
    public bool DeleteSelectedSaveSlot()
    {
        bool deleted = _content.DeleteSaveSlot(SelectedSaveSlot);
        _saveManagerStatus = deleted
            ? $"Deleted Slot {SelectedSaveSlot + 1}."
            : $"Slot {SelectedSaveSlot + 1} is already empty.";
        Highlight();
        if (SaveManagerOpen) RefreshSaveManager();
        return deleted;
    }

    /// <summary>Applies <see cref="RetailContent.BgmVolumeDb"/> and <see cref="RetailContent.SfxVolumeDb"/> to live title players.</summary>
    public void SyncAudioVolumes()
    {
        if (_bgmPlayer is not null) _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
        if (_sfxPlayer is not null) _sfxPlayer.VolumeDb = _content.EffectiveSfxVolumeDb;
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
        _bgmPlayer ??= new AudioStreamPlayer { VolumeDb = _content.EffectiveBgmVolumeDb };
        if (_bgmPlayer.GetParent() is null) AddChild(_bgmPlayer);
        _bgmPlayer.Stream = stream;
        _bgmPlayer.VolumeDb = _content.EffectiveBgmVolumeDb;
        _bgmPlayer.Play();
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

        // The menu, in the disc's own words, rendered with the retail executable's 24x24 bitmap font.
        FontFile? retailFont = _content.CreateGodotFont(Wild3FontFace.Main24);
        _menu = new Control { AnchorRight = 1, AnchorBottom = 1 };
        picture.AddChild(_menu);
        var menuBack = new PanelContainer
        {
            OffsetLeft = 288,
            OffsetTop = MenuTop - 12,
            OffsetRight = 616,
            OffsetBottom = MenuTop + title.Items.Count * MenuStep + 56,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        menuBack.AddThemeStyleboxOverride("panel", CreateFrameStyle(
            new Color(0.05f, 0.08f, 0.18f, 0.78f),
            new Color(0.90f, 0.76f, 0.38f, 0.90f),
            cornerRadius: 4));
        _menu.AddChild(menuBack);
        _labels = new Label[title.Items.Count];
        for (int index = 0; index < title.Items.Count; index++)
        {
            var label = new Label
            {
                Text = title.Items[index].Label,
                HorizontalAlignment = HorizontalAlignment.Right,
                AnchorRight = 1,
                AnchorBottom = 1,
                OffsetRight = -MenuRight,
                OffsetTop = MenuTop + index * MenuStep,
                OffsetBottom = MenuTop + index * MenuStep + FontSize + 8,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (retailFont is not null) label.AddThemeFontOverride("font", retailFont);
            label.AddThemeFontSizeOverride("font_size", FontSize);
            label.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.85f));
            label.AddThemeConstantOverride("shadow_offset_x", 2);
            label.AddThemeConstantOverride("shadow_offset_y", 2);
            _menu.AddChild(label);
            _labels[index] = label;
        }
        _menuCursor = new Label
        {
            Text = ">>",
            OffsetLeft = 298,
            OffsetTop = MenuTop,
            OffsetRight = 336,
            OffsetBottom = MenuTop + FontSize + 8,
            Modulate = new Color(1.0f, 0.88f, 0.36f, 1.0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (retailFont is not null) _menuCursor.AddThemeFontOverride("font", retailFont);
        _menuCursor.AddThemeFontSizeOverride("font_size", FontSize);
        _menuCursor.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.85f));
        _menuCursor.AddThemeConstantOverride("shadow_offset_x", 2);
        _menuCursor.AddThemeConstantOverride("shadow_offset_y", 2);
        _menu.AddChild(_menuCursor);

        _menu.AddChild(new ColorRect
        {
            Color = new Color(0.90f, 0.76f, 0.38f, 0.65f),
            OffsetLeft = 300,
            OffsetTop = MenuTop + title.Items.Count * MenuStep + 3,
            OffsetRight = 604,
            OffsetBottom = MenuTop + title.Items.Count * MenuStep + 5,
            MouseFilter = MouseFilterEnum.Ignore,
        });

        _slotLabel = new Label
        {
            OffsetLeft = 296,
            OffsetTop = MenuTop + title.Items.Count * MenuStep + 10,
            OffsetRight = 604,
            OffsetBottom = MenuTop + title.Items.Count * MenuStep + 32,
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = new Color(0.95f, 0.90f, 0.65f, 0.95f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        FontFile? slotFont = _content.CreateGodotFont(Wild3FontFace.Compact16);
        if (slotFont is not null) _slotLabel.AddThemeFontOverride("font", slotFont);
        _slotLabel.AddThemeFontSizeOverride("font_size", 14);
        _menu.AddChild(_slotLabel);

        var exHint = new Label
        {
            Text = "[L/R] Slot   [Select] EX File Theater",
            OffsetLeft = 296,
            OffsetTop = MenuTop + title.Items.Count * MenuStep + 32,
            OffsetRight = 604,
            OffsetBottom = MenuTop + title.Items.Count * MenuStep + 52,
            HorizontalAlignment = HorizontalAlignment.Right,
            Modulate = new Color(0.76f, 0.86f, 1.0f, 0.90f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (slotFont is not null) exHint.AddThemeFontOverride("font", slotFont);
        exHint.AddThemeFontSizeOverride("font_size", 12);
        _menu.AddChild(exHint);

        _savePanel = new PanelContainer
        {
            Visible = false,
            OffsetLeft = 36,
            OffsetTop = 52,
            OffsetRight = 604,
            OffsetBottom = 418,
        };
        _savePanel.AddThemeStyleboxOverride("panel", CreateFrameStyle(
            new Color(0.05f, 0.08f, 0.20f, 0.92f),
            new Color(0.92f, 0.78f, 0.40f, 0.96f),
            cornerRadius: 6, marginH: 14, marginV: 10));
        var saveVBox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        saveVBox.AddThemeConstantOverride("separation", 6);
        _prologueStrip = new HBoxContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 64) };
        _prologueStrip.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < 4; i++)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", CreateFrameStyle(
                new Color(0.05f, 0.08f, 0.20f, 0.90f),
                new Color(0.92f, 0.78f, 0.40f, 0.96f),
                marginH: 4, marginV: 4));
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
        saveVBox.AddChild(_savePanelLabel);
        _savePanel.AddChild(saveVBox);
        picture.AddChild(_savePanel);
        Highlight();

        // Start retail title BGM from BGM/WA3BGM.DAT when available.
        if (_content.LoadBgmTrack(1, maxSeconds: 0) is { } bgmStream)
        {
            _bgmPlayer = new AudioStreamPlayer { Stream = bgmStream, VolumeDb = _content.EffectiveBgmVolumeDb };
            AddChild(_bgmPlayer);
            _bgmPlayer.Play();
        }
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

    /// <summary>Paints the selection.</summary>
    private void Highlight()
    {
        if (_content.TitleScreen is not { } title) return;
        var selected = new Color(1.0f, 0.90f, 0.40f, 1.0f);
        var resting = new Color(0.92f, 0.94f, 0.98f, 0.95f);
        bool hasSave = _content.HasSaveInSlot(SelectedSaveSlot);
        for (int index = 0; index < _labels.Length; index++)
        {
            Color c = index == _selected ? selected : resting;
            if (!hasSave && index < title.Items.Count && title.Items[index].Id == Wild3Title.Item.SaveData)
                c = new Color(c.R, c.G, c.B, index == _selected ? 0.95f : 0.68f);
            _labels[index].AddThemeColorOverride("font_color", c);
        }
        if (_menuCursor is not null)
        {
            _menuCursor.OffsetTop = MenuTop + _selected * MenuStep;
            _menuCursor.OffsetBottom = MenuTop + _selected * MenuStep + FontSize + 8;
        }
        if (_slotLabel is not null)
        {
            if (_content.ReadSaveSlotSummary(SelectedSaveSlot) is { } sum)
            {
                string chTag = sum.Chapter == 0 ? "Prol" : $"Ch.{sum.Chapter}";
                string clr = sum.GameCleared ? " [CLEAR*]" : "";
                _slotLabel.Text = $"Slot {SelectedSaveSlot + 1}: {sum.LeaderName} Lv{sum.LeaderLevel} {chTag} ({sum.CompletionPercent.ToString("0.0", CultureInfo.InvariantCulture)}%) {sum.Gella}G{clr}";
            }
            else
                _slotLabel.Text = $"Slot {SelectedSaveSlot + 1}: Empty";
        }
    }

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
            if (_startFrames >= LogoFadeFrames + MenuDelayFrames) _startFrames = -1;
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
        if (_moveUp || _moveDown || _confirm) _idleSeconds = 0f;
        if (_moveUp && _selected > 0)
        {
            _selected--;
            Highlight();
            PlaySfx(4);
        }
        else if (_moveDown && _selected < count - 1)
        {
            _selected++;
            Highlight();
            PlaySfx(4);
        }
        _moveUp = false;
        _moveDown = false;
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
        PlaySfx(7);
        if (_content.TitleScreen is not { } title) return;
        var item = title.Items[_selected];
        if (item.Id == Wild3Title.Item.Settings)
        {
            _settings.Open();
            return;
        }
        if (item.Id == Wild3Title.Item.NewGame)
        {
            // Retail New Game goes straight to the opening stage; the movie belongs to the boot, not to New Game.
            StartNewGame();
            return;
        }
        if (item.Id == Wild3Title.Item.OpeningMovie)
        {
            if (!File.Exists(_content.OpeningMovie))
            {
                _notice.Text = "The opening movie is not in the installation.";
                _notice.Visible = true;
                return;
            }
            // The console's own movie, opened here and played by the engine's own player.
            StartOpeningMovie();
            return;
        }
        if (item.Id == Wild3Title.Item.SaveData)
        {
            OpenSaveManager();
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
            if (input.IsActionPressed("ps_up")) { SelectPrologueIndex(-1); PlaySfx(4); }
            else if (input.IsActionPressed("ps_down")) { SelectPrologueIndex(1); PlaySfx(4); }
            else if (input.IsActionPressed("ps_circle") || input.IsActionPressed("ps_start")) { PlaySfx(7); ConfirmPrologueSelection(); }
            else if (input.IsActionPressed("ps_cross")) { ClosePrologueSelect(); PlaySfx(4); }
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (SoundTestOpen)
        {
            if (input.IsActionPressed("ps_left")) { _soundTestCursor = (_soundTestCursor - 1 + Wild3BgmArchive.TrackCount) % Wild3BgmArchive.TrackCount; RefreshSoundTest(); PlaySfx(4); }
            else if (input.IsActionPressed("ps_right")) { _soundTestCursor = (_soundTestCursor + 1) % Wild3BgmArchive.TrackCount; RefreshSoundTest(); PlaySfx(4); }
            else if (input.IsActionPressed("ps_up")) { CycleTheaterMovie(-1); PlaySfx(4); }
            else if (input.IsActionPressed("ps_down")) { CycleTheaterMovie(1); PlaySfx(4); }
            else if (input.IsActionPressed("ps_square")) { PlaySelectedTheaterMovie(); }
            else if (input.IsActionPressed("ps_circle") || input.IsActionPressed("ps_start")) { PlaySoundTestTrack(_soundTestCursor); RefreshSoundTest(); }
            else if (input.IsActionPressed("ps_l1")) { UnlockNextExFileExtra(); PlaySfx(4); }
            else if (input is InputEventKey { Pressed: true, Keycode: Key.M }) { ToggleAudioMute(); RefreshSoundTest(); }
            else if (input.IsActionPressed("ps_cross") || input.IsActionPressed("ps_select")) { CloseSoundTest(); PlaySfx(4); }
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (SaveManagerOpen)
        {
            if (input.IsActionPressed("ps_up")) { CycleSaveSlot(-1); PlaySfx(4); }
            else if (input.IsActionPressed("ps_down")) { CycleSaveSlot(1); PlaySfx(4); }
            else if (input.IsActionPressed("ps_square"))
            {
                CopySelectedSaveSlot();
                PlaySfx(7);
            }
            else if (input.IsActionPressed("ps_triangle"))
            {
                DeleteSelectedSaveSlot();
                PlaySfx(4);
            }
            else if (input.IsActionPressed("ps_circle") || input.IsActionPressed("ps_start"))
            {
                if (_content.LoadCampaign(SelectedSaveSlot))
                {
                    PlaySfx(7);
                    CloseSaveManager();
                    _bgmPlayer?.Stop();
                    _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
                }
                else
                {
                    _content.SaveCampaign(SelectedSaveSlot);
                    _notice.Text = $"Saved campaign to Slot {SelectedSaveSlot + 1}.";
                    _notice.Visible = true;
                    RefreshSaveManager();
                    PlaySfx(7);
                }
            }
            else if (input.IsActionPressed("ps_cross"))
            {
                CloseSaveManager();
                PlaySfx(4);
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
        else if (input.IsActionPressed("ps_left")) { CycleSaveSlot(-1); PlaySfx(4); }
        else if (input.IsActionPressed("ps_right")) { CycleSaveSlot(1); PlaySfx(4); }
        else if (input is InputEventKey { Pressed: true, Keycode: Key.M }) { ToggleAudioMute(); }
        else if (input.IsActionPressed("ps_select")) { OpenSoundTest(); PlaySfx(7); }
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
        PlaySfx(7);
    }

    private void FinishActiveMovie()
    {
        if (Movie is { } movie)
        {
            movie.QueueFree();
            Movie = null;
        }
        if (_bootSequence)
        {
            _bootSequence = false;
            BeginBootCards();
            return;
        }
        _bgmPlayer?.Play();
    }

    private void BeginBootCards()
    {
        _bgmPlayer?.Stop();
        _titlePicture.Visible = false;
        _bootCardFrames = 0;
    }

    /// <summary>One frame of the boot's cards: black, the Presents card in, held and out, then black before the title.</summary>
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
        if (frame < BootBlackFrames + 2 * CardFadeFrames + CardHoldFrames + CardGapFrames) return;
        _bootCardFrames = -1;
        BeginIntro();
    }

    /// <summary>The title arrives: the logo shrinks into place as it fades in, and the title music starts.</summary>
    private void BeginIntro()
    {
        _titlePicture.Visible = true;
        _introFrames = 0;
        _blinkFrames = 0;
        if (_bgmPlayer is { Playing: false } bgm) bgm.Play();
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
        _content.World.Clear();
        if (_content.Catalog is { } catalog) _content.World.ConvergeFullParty(catalog);
        _content.World.ActiveLeaderIndex = 0;
        _content.World.StageModule = _content.Interpreter is { } ngInterp ? ngInterp.Stage("d50.bin").Index : -1;
        _content.World.MapSlice = -1;
        if (!changeScene) return;
        _bgmPlayer?.Stop();
        _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(StageScene.Scene);
    }

    private void StartOpeningMovie()
    {
        var player = new MoviePlayer { Name = "Opening Movie" };
        AddChild(player);
        player.Start(PS2Movie.Open(_content.ResolveOpeningMovie(_content.World.CurrentChapter)));
        _bgmPlayer?.Stop();
        Movie = player;
    }

    private void PlaySfx(int clipIndex)
    {
        if (_content.LoadSfxClip(clipIndex) is not { } clip) return;
        _sfxPlayer ??= new AudioStreamPlayer();
        if (_sfxPlayer.GetParent() is null) AddChild(_sfxPlayer);
        _sfxPlayer.VolumeDb = _content.EffectiveSfxVolumeDb;
        _sfxPlayer.Stream = clip;
        _sfxPlayer.Play();
    }

    public override void _ExitTree()
    {
        if (_bgmPlayer is not null) { _bgmPlayer.Stop(); _bgmPlayer.Stream = null; }
        if (_sfxPlayer is not null) { _sfxPlayer.Stop(); _sfxPlayer.Stream = null; }
    }
}
