// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Installation;

namespace Wol.Games.Wild3.Runtime;

/// <summary>
/// Holds what the player installed from their own disc. Without a verified installation nothing from Wild Arms 3 is
/// available and the game stays on its installer screen.
/// </summary>
public partial class RetailContent : Node
{
    /// <summary>Where the installation lives unless the player chooses another place.</summary>
    public const string DefaultRoot = "user://wildarms3";

    /// <summary>The installation's root, as Godot sees it.</summary>
    public string Root { get; private set; } = DefaultRoot;

    /// <summary>The installation's root, as the file system sees it.</summary>
    public string GlobalRoot => ProjectSettings.GlobalizePath(Root);

    /// <summary>Empty when a complete installation is loaded; otherwise the reason the game cannot start.</summary>
    public string Failure { get; private set; } = "Wild Arms 3 has not been installed from your disc yet.";

    /// <summary>Whether the game may start.</summary>
    public bool Installed => Failure.Length == 0;

    /// <summary>The interpreter that runs the game's scripts, once the installation is loaded.</summary>
    public Wild3Interpreter? Interpreter { get; private set; }

    /// <summary>The campaign state the scripts read and write.</summary>
    public Wild3World World { get; private set; } = new(Wild3World.RetailFlagCount);

    /// <summary>The retail executable, once the installation is loaded.</summary>
    public Wild3Executable? Executable { get; private set; }

    /// <summary>The title screen, read from the retail executable.</summary>
    public Wild3Title? TitleScreen { get; private set; }

    /// <summary>The titles of the game's stages, read from the retail executable.</summary>
    public Wild3StageTitle? StageTitles { get; private set; }

    /// <summary>The retail bitmap font (24x24 and 16x16 faces + kerning metrics) read from <c>SCUS_972.03</c>.</summary>
    public Wild3Font? RetailFont { get; private set; }

    /// <summary>The streaming music archive (<c>BGM/WA3BGM.DAT</c>, 126 tracks) indexed from <c>SCUS_972.03</c>.</summary>
    public Wild3BgmArchive? Bgm { get; private set; }

    /// <summary>The retail gameplay catalogs (party names, 442 monsters, 1,024 skills, 256 items) read from <c>SCUS_972.03</c>.</summary>
    public Wild3Catalog? Catalog { get; private set; }

    /// <summary>Slot 0 (<c>0x8000</c>): system UI &amp; fanfare sound effects bank (<c>SYS/SYS.BIN</c> block 12 <c>SShd</c> + <c>BD</c>, 126 tracks).</summary>
    public Wild3SfxBank? SfxBank { get; private set; }

    /// <summary>Slot 1 (<c>0x4000</c> on field): shared field SFX bank (<c>STG/STGSE.BIN[104]</c> + <c>SCUS_972.03 0x0044BA3C</c>, 72 tracks).</summary>
    public Wild3SfxBank? FieldSharedSfxBank { get; private set; }

    /// <summary>Slot 1 (<c>0x4000</c> in battle): core battle SFX bank (<c>BTL/BTLSE.BIN[1]</c> + <c>SCUS_972.03 0x0044CA9C</c>, 45 tracks).</summary>
    public Wild3SfxBank? BattleSfxBank { get; private set; }

    /// <summary>Slot 2 (<c>0x2000</c> in battle): Arcana/Force/effect battle SFX bank (<c>BTL/BTLSE.BIN[4]</c> + <c>SCUS_972.03 0x0044DA1C</c>, 24 tracks).</summary>
    public Wild3SfxBank? BattleMagicSfxBank { get; private set; }

    /// <summary>The battle monster archive (<c>BTL/BTLMON.BIN</c>, 440 monsters) indexed from <c>SCUS_972.03</c>.</summary>
    public Wild3MonsterArchive? Monsters { get; private set; }
    public Wild3FieldModelArchive? FieldModels { get; private set; }
    public Wild3BattleArenaArchive? BattleArenas { get; private set; }
    public Wild3BattleEffectArchive? GuardianEffects { get; private set; }
    public Wild3BattleEffectArchive? BattleEffects { get; private set; }
    public Wild3BattleOverlayArchive? BattleOverlays { get; private set; }
    public Wild3BattleMapProgramArchive? BattleMapPrograms { get; private set; }
    public Wild3AnimationArchive? StageAnimations { get; private set; }
    public Wild3AnimationArchive? OverworldAnimations { get; private set; }

    /// <summary>The retail system UI/window archive (<c>SYS/SYS.BIN</c>, 14 blocks).</summary>
    public Wild3SysArchive? SysArchive { get; private set; }

    /// <summary>Path of the installed <c>BTL/BTLMON.BIN</c> archive.</summary>
    public string MonsterPath => Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3MonsterArchive.File);

    /// <summary>Path of the installed <c>BGM/WA3BGM.DAT</c> archive.</summary>
    public string BgmPath => Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BgmArchive.File);

    /// <summary>Path of the installed <c>STG/STGMAP.BIN</c> archive.</summary>
    public string MapPath => Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3Map.File);

    /// <summary>The path of the disc's opening movie, as the file system sees it.</summary>
    public string OpeningMovie => Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BGM", "OPEN01.PSS");

    /// <summary>Retail Wild Arms 3 dynamic anime opening movies indexed by campaign chapter (8 variants on disc).</summary>
    public static readonly string[] OpeningMovieFiles =
    [
        "OPEN01.PSS",
        "OPEN02.PSS",
        "OPEN03.PSS",
        "OPEN05.PSS",
        "OPEN07.PSS",
        "OPEN09.PSS",
        "OPEN10.PSS",
        "OPEN12.PSS",
    ];

    /// <summary>Returns the chapter-matched retail opening FMV path (<c>BGM/OPEN01.PSS</c>..<c>OPEN12.PSS</c>).</summary>
    public string ResolveOpeningMovie(int chapter = 0)
    {
        int idx = Math.Clamp(chapter, 0, OpeningMovieFiles.Length - 1);
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BGM", OpeningMovieFiles[idx]);
        return File.Exists(path) ? path : OpeningMovie;
    }

    /// <summary>Returns one of the 4 retail intermission/pause FMVs (<c>BGM/STOP01.PSS</c>..<c>STOP04.PSS</c>).</summary>
    public string ResolveIntermissionMovie(int index)
    {
        int idx = Math.Clamp(index, 0, 3) + 1;
        return Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BGM", $"STOP0{idx}.PSS");
    }

    /// <summary>Path of the retail Ending FMV (<c>BGM/END001.PSS</c>).</summary>
    public string EndingMovie => Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BGM", "END001.PSS");

    /// <summary>
    /// Resolves Hook 2103 (<c>SCUS_972.03 0x001B40C0</c>) movie register <paramref name="hookV0"/> (81..97) via
    /// <see cref="Wild3Executable.ScriptMovies"/> to its installed <c>BGM/*.PSS</c> path, falling back to the
    /// nearest existing opening chapter movie for unused US-disc aliases (<c>open04/06/08/11</c>).
    /// </summary>
    public string? ResolveScriptMovie(int hookV0)
    {
        string? fileName = Executable?.ScriptMovieFileName(hookV0);
        if (fileName is null) return null;
        string direct = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BGM", fileName);
        if (File.Exists(direct)) return direct;
        int idx = hookV0 - Wild3Executable.ScriptMovieBaseIndex;
        if (idx >= 0 && idx < 12)
        {
            for (int probe = idx - 1; probe >= 0; probe--)
            {
                string? fallbackName = Executable?.ScriptMovieFileName(Wild3Executable.ScriptMovieBaseIndex + probe);
                if (fallbackName is null) continue;
                string fallback = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BGM", fallbackName);
                if (File.Exists(fallback)) return fallback;
            }
        }
        return null;
    }

    public override void _Ready()
    {
        foreach (string argument in OS.GetCmdlineUserArgs())
            if (argument.StartsWith("--install-root=", StringComparison.Ordinal)) Root = argument["--install-root=".Length..];
        Reload();
    }

    /// <summary>Loads the installation, or records why it cannot be used.</summary>
    public void Reload()
    {
        Interpreter = null;
        Executable = null;
        TitleScreen = null;
        StageTitles = null;
        RetailFont = null;
        Bgm = null;
        Catalog = null;
        SfxBank = null;
        FieldSharedSfxBank = null;
        BattleSfxBank = null;
        BattleMagicSfxBank = null;
        _sfxTrackCache.Clear();
        _monsterSfxCache.Clear();
        _actionSfxCache.Clear();
        Monsters = null;
        FieldModels = null;
        BattleArenas = null;
        GuardianEffects = null;
        BattleEffects = null;
        BattleOverlays = null;
        _battleOverlayCueCache.Clear();
        BattleMapPrograms = null;
        _battleMapProgramInfoCache.Clear();
        StageAnimations = null;
        OverworldAnimations = null;
        _cachedMap = null;
        _stageTextureMapCache.Clear();
        _icons.Clear();
        _commandIcons.Clear();
        _dimmedCommandIcons.Clear();
        _buttonPrompts.Clear();
        _sysPictures.Clear();
        _continueBannerTex = null;
        _celSketchPass = null;
        _celSketchShader = null;
        _celSketchAlphaShader = null;
        try
        {
            var installation = new RetailInstallation(GlobalRoot);
            string failure = installation.Check();
            if (failure.Length != 0) throw new FileNotFoundException(failure);
            byte[] programs = File.ReadAllBytes(installation.InstalledFile(Wild3StageModule.File));
            byte[] data = File.ReadAllBytes(installation.InstalledFile(Wild3EventData.File));
            byte[] executable = File.ReadAllBytes(installation.InstalledFile(Wild3Executable.File));
            Executable = new Wild3Executable(executable);
            Interpreter = new Wild3Interpreter(
                Wild3StageModule.ReadAll(programs),
                new Wild3EventData(data, Executable.StageImages));
            TitleScreen = Wild3Title.Read(Executable);
            StageTitles = Wild3StageTitle.Read(executable);
            RetailFont = new Wild3Font(executable);
            Catalog = new Wild3Catalog(executable);
            World.ExperienceTable = Executable.ExperienceTable;
            World.PersonalSkillRecords = Executable.PersonalSkills;
            World.DrifterStatsByLevel = Executable.DrifterStatsByLevel;
            World.MediumStatBonuses = Executable.MediumStatBonuses;
            World.DrifterStartLevels = Executable.DrifterStartLevels;
            World.DrifterArmLoads = Executable.DrifterArmLoads;
            World.DrifterArms = Executable.DrifterArms;
            World.SyncRetailArmNames(Executable);
            World.SyncSandcraftPartStats(Executable);
            Catalog.EnsureDefaultParty(World);
            string sysFile = installation.InstalledFile(Wild3SfxBank.File);
            if (File.Exists(sysFile)) SfxBank = new Wild3SfxBank(File.ReadAllBytes(sysFile));
            string stgSeFile = installation.InstalledFile(Wild3SfxBank.StageSfxFile);
            if (File.Exists(stgSeFile))
            {
                using FileStream s = File.OpenRead(stgSeFile);
                FieldSharedSfxBank = Wild3SfxBank.ReadArchiveBankWithExecutableHeader(
                    executable, Wild3SfxBank.StageSfxTableAddress, Wild3SfxBank.StageSfxBankCount,
                    s, s.Length, Wild3SfxBank.FieldSharedBankIndex, Wild3SfxBank.FieldSharedSshdAddress);
            }
            string btlSeFile = installation.InstalledFile(Wild3SfxBank.BattleSfxFile);
            if (File.Exists(btlSeFile))
            {
                using FileStream s = File.OpenRead(btlSeFile);
                BattleSfxBank = Wild3SfxBank.ReadArchiveBankWithExecutableHeader(
                    executable, Wild3SfxBank.BattleSfxTableAddress, Wild3SfxBank.BattleSfxBankCount,
                    s, s.Length, Wild3SfxBank.BattleCoreBankIndex, Wild3SfxBank.BattleCoreSshdAddress);
                BattleMagicSfxBank = Wild3SfxBank.ReadArchiveBankWithExecutableHeader(
                    executable, Wild3SfxBank.BattleSfxTableAddress, Wild3SfxBank.BattleSfxBankCount,
                    s, s.Length, Wild3SfxBank.BattleMagicBankIndex, Wild3SfxBank.BattleMagicSshdAddress);
            }
            string monFile = installation.InstalledFile(Wild3MonsterArchive.File);
            if (File.Exists(monFile)) Monsters = new Wild3MonsterArchive(executable, new FileInfo(monFile).Length);
            string stgOutFile = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3FieldModelArchive.FieldOutFile);
            string stgObjFile = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3FieldModelArchive.FieldObjFile);
            if (File.Exists(stgOutFile) && File.Exists(stgObjFile))
            {
                _cachedStgOutBytes = File.ReadAllBytes(stgOutFile);
                _cachedStgObjBytes = File.ReadAllBytes(stgObjFile);
                FieldModels = new Wild3FieldModelArchive(_cachedStgOutBytes, _cachedStgObjBytes);
            }
            string karFile = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.ArenaFile);
            string odtFile = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.BattleObjectFile);
            if (File.Exists(karFile) && File.Exists(odtFile))
            {
                byte[] odtHead = new byte[256];
                long odtLen;
                using (FileStream fs = File.OpenRead(odtFile)) { odtLen = fs.Length; _ = fs.Read(odtHead, 0, odtHead.Length); }
                BattleArenas = new Wild3BattleArenaArchive(File.ReadAllBytes(karFile), odtHead, odtLen);
            }
            string guardFile = installation.InstalledFile(Wild3BattleEffectArchive.GuardianFile);
            if (File.Exists(guardFile)) { using FileStream fs = File.OpenRead(guardFile); GuardianEffects = new Wild3BattleEffectArchive(fs); }
            string vfxFile = installation.InstalledFile(Wild3BattleEffectArchive.BattleEffectFile);
            if (File.Exists(vfxFile))
            {
                using FileStream fs = File.OpenRead(vfxFile);
                BattleEffects = new Wild3BattleEffectArchive(fs);
                World.LombardiaStatsByLevel = BattleEffects.DecodeLevelScalingTable(fs);
            }
            string ovrFile = installation.InstalledFile(Wild3BattleOverlayArchive.File);
            if (File.Exists(ovrFile)) { using FileStream fs = File.OpenRead(ovrFile); BattleOverlays = Wild3BattleOverlayArchive.Open(fs); }
            string dmepFile = installation.InstalledFile(Wild3BattleMapProgramArchive.File);
            if (File.Exists(dmepFile)) { using FileStream fs = File.OpenRead(dmepFile); BattleMapPrograms = Wild3BattleMapProgramArchive.Open(fs); }
            string stgAnmFile = installation.InstalledFile(Wild3AnimationArchive.StageAnimFile);
            if (File.Exists(stgAnmFile))
            {
                byte[] anmHead = new byte[2048];
                long anmLen;
                using (FileStream fs = File.OpenRead(stgAnmFile)) { anmLen = fs.Length; _ = fs.Read(anmHead, 0, anmHead.Length); }
                StageAnimations = new Wild3AnimationArchive(anmHead, anmLen);
            }
            string outAnmFile = installation.InstalledFile(Wild3AnimationArchive.OverworldAnimFile);
            if (File.Exists(outAnmFile))
            {
                byte[] anmHead = new byte[512];
                long anmLen;
                using (FileStream fs = File.OpenRead(outAnmFile)) { anmLen = fs.Length; _ = fs.Read(anmHead, 0, anmHead.Length); }
                OverworldAnimations = new Wild3AnimationArchive(anmHead, anmLen);
            }
            string bgmFile = installation.InstalledFile(Wild3BgmArchive.File);
            if (File.Exists(bgmFile))
                Bgm = new Wild3BgmArchive(executable, new FileInfo(bgmFile).Length);
            string sysArchiveFile = installation.InstalledFile(Wild3SysArchive.File);
            if (File.Exists(sysArchiveFile))
                SysArchive = new Wild3SysArchive(File.ReadAllBytes(sysArchiveFile));
            Failure = "";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Failure = error.Message;
        }
    }

    /// <summary>Builds a Godot <see cref="FontFile"/> from the retail executable's 4-bit glyph atlas and kerning table.</summary>
    /// <summary>The character the field sets a notice's later lines in with: no ink, the star's advance.</summary>
    public const char NoticeIndent = '\u2002';

    /// <summary>How far a notice's later lines are set in, in the 24-pixel face, measured off the longplay.</summary>
    public const float NoticeIndentWidth = 19f;

    public FontFile? CreateGodotFont(Wild3FontFace face = Wild3FontFace.Main24)
    {
        if (RetailFont is not { } rf) return null;
        int size = Wild3Font.GlyphSize(face);
        var (pixels, width, height, cols) = rf.BuildAtlasRgba(face, 170);
        var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        var font = new FontFile
        {
            FixedSize = size,
            FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled,
        };
        var sizeKey = new Vector2I(size, 0);
        font.SetTextureImage(0, sizeKey, 0, image);
        font.SetCacheAscent(0, size, size * 0.85f);
        font.SetCacheDescent(0, size, size * 0.15f);
        // the printable ASCII, and the corner quotes 「 」 that open and close a speaker's lines (Shift-JIS 0x8175, 0x8176)
        var characters = new List<(int Char, int Slot)>();
        for (int ascii = 0x20; ascii <= 0x7E; ascii++) characters.Add((ascii, rf.SlotOf((char)ascii)));
        characters.Add(('\u300C', rf.SlotOfCode(0x8175)));
        characters.Add(('\u300D', rf.SlotOfCode(0x8176)));
        // the parenthesis an escaped \( or \) draws (0x8169, 0x816A); a bare one draws a title's corner brackets
        characters.Add(('\uFF08', rf.SlotOfCode(0x8169)));
        characters.Add(('\uFF09', rf.SlotOfCode(0x816A)));
        // a notice's lines after its first hang under the text after its star: an empty glyph
        characters.Add((NoticeIndent, rf.SlotOfCode(0x8196)));
        // the stars of the Character Selection's difficulty, filled and open (Shift-JIS 0x819A, 0x8199)
        characters.Add(('\u2605', rf.SlotOfCode(0x819A)));
        characters.Add(('\u2606', rf.SlotOfCode(0x8199)));
        foreach ((int ch, int slot) in characters)
        {
            if (slot < 0 || slot >= 170) continue;
            Wild3GlyphMetrics m = rf.MetricsOf(slot, face);
            // the executable's own layout: each glyph advances by its face's metric less one, the space by 7
            float advance = ch < 0x80 ? rf.AdvanceOf((char)ch, face) : m.Advance - 1;
            // the longplay's library notice sets its later lines 18 pixels right of its star's ink (38 to 56)
            if (ch == NoticeIndent) advance = NoticeIndentWidth * size / 24f;
            if (ch == 0x20 || ch == NoticeIndent)
            {
                font.SetGlyphSize(0, sizeKey, ch, Vector2.Zero);
                font.SetGlyphAdvance(0, size, ch, new Vector2(advance, 0));
                continue;
            }
            int gx = (slot % cols) * size;
            int gy = (slot / cols) * size;
            font.SetGlyphTextureIdx(0, sizeKey, ch, 0);
            font.SetGlyphUVRect(0, sizeKey, ch, new Rect2(gx, gy, size, size));
            font.SetGlyphSize(0, sizeKey, ch, new Vector2(size, size));
            font.SetGlyphOffset(0, sizeKey, ch, new Vector2(m.LeftBearing, -size * 0.85f));
            font.SetGlyphAdvance(0, size, ch, new Vector2(advance, 0));
        }
        return font;
    }

    /// <summary>The Load window's bold slab-serif face out of <c>SYS/SYS.BIN</c>: 12-pixel cells, 16 rows tall.</summary>
    public FontFile? CreateBoldFont()
    {
        if (SysArchive is not { } sys) return null;
        const int size = Wild3SysArchive.BoldFaceHeight, cell = Wild3SysArchive.BoldFaceCell;
        byte[] coverage = sys.BoldFaceCoverage();
        var pixels = new byte[coverage.Length * 4];
        for (int i = 0; i < coverage.Length; i++)
        {
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = 255;
            pixels[i * 4 + 3] = coverage[i];
        }
        var font = new FontFile { FixedSize = size, FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled };
        var sizeKey = new Vector2I(size, 0);
        font.SetGlyphAdvance(0, size, ' ', new Vector2(cell, 0));
        font.SetGlyphSize(0, sizeKey, ' ', Vector2.Zero);
        font.SetTextureImage(0, sizeKey, 0, Image.CreateFromData(Wild3SysArchive.BoldFaceSheetWidth, size, false, Image.Format.Rgba8, pixels));
        font.SetCacheAscent(0, size, size * 0.85f);
        font.SetCacheDescent(0, size, size * 0.15f);
        for (int index = 0; index < Wild3SysArchive.BoldFaceCharacters.Length; index++)
        {
            char ch = Wild3SysArchive.BoldFaceCharacters[index];
            font.SetGlyphAdvance(0, size, ch, new Vector2(cell, 0));
            font.SetGlyphTextureIdx(0, sizeKey, ch, 0);
            font.SetGlyphUVRect(0, sizeKey, ch, new Rect2(index * cell, 0, cell, size));
            font.SetGlyphSize(0, sizeKey, ch, new Vector2(cell, size));
            font.SetGlyphOffset(0, sizeKey, ch, new Vector2(0, -size * 0.85f));
        }
        return font;
    }

    /// <summary>Reads the attract stage's pictures (slice 904: key art, Wild Arms 3 logo, Sony legal / PUSH START).</summary>
    public IReadOnlyList<Wild3PictureSheet>? LoadAttractPictures() => LoadSlicePictures(904);

    /// <summary>Reads the pictures a map slice carries, such as the D50 opening's clouds and captions in slice 905.</summary>
    private Wild3Map? _cachedMap;
    private readonly Dictionary<int, Dictionary<int, (ImageTexture Tex, bool HasAlpha, bool HasSemiAlpha)>> _stageTextureMapCache = [];

    private Wild3Map? GetCachedMap()
    {
        if (_cachedMap is not null) return _cachedMap;
        if (Executable is not { } exe || !File.Exists(MapPath)) return null;
        return _cachedMap = new Wild3Map(MapPath, exe);
    }

    public IReadOnlyList<Wild3PictureSheet>? LoadSlicePictures(int slice)
    {
        if (GetCachedMap() is not { } map) return null;
        return slice >= 0 && slice < map.Slices.Count ? map.Pictures(map.Slices[slice]) : null;
    }

    /// <summary>The retail Load window's two Memory Cards, SLOT 1 and SLOT 2, of 15 files each.</summary>
    public const int SaveCardCount = 2, SaveFilesPerCard = 15;

    /// <summary>Number of campaign save files: card <c>n</c>'s file <c>f</c> is <c>n * 15 + f</c>.</summary>
    public const int SaveSlotCount = SaveCardCount * SaveFilesPerCard;

    /// <summary>Path of the player's primary (slot 0) campaign save file.</summary>
    public string SavePath => SavePathForSlot(0);

    /// <summary>Returns the file path for save file <paramref name="slot"/> (0..29).</summary>
    public string SavePathForSlot(int slot)
    {
        int clamped = Math.Clamp(slot, 0, SaveSlotCount - 1);
        return clamped == 0 ? Path.Combine(GlobalRoot, "save.bin") : Path.Combine(GlobalRoot, $"save_slot_{clamped}.bin");
    }

    /// <summary>True when a campaign save exists in <paramref name="slot"/>.</summary>
    public bool HasSaveInSlot(int slot) => File.Exists(SavePathForSlot(slot));

    /// <summary>Writes the current <see cref="World"/> campaign state to <paramref name="slot"/> (default slot 0).</summary>
    private static void WriteAllBytesAtomic(string path, byte[] data)
    {
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>True after returning to Title from a Battle Game Over so the next Save Load increments <see cref="Wild3World.GameOverCount"/> / <c>V[41]</c> (<c>SCUS_972.03 0x0028C190..0x0028C1B0</c>).</summary>
    public bool PendingContinueAfterGameOver { get; set; }

    public void SaveCampaign(int slot = 0)
    {
        Directory.CreateDirectory(GlobalRoot);
        World.RecordRetailSave();
        WriteAllBytesAtomic(SavePathForSlot(slot), World.SaveToBytes());
    }

    /// <summary>Loads <see cref="World"/> from <paramref name="slot"/> when present and runs retail post-load cleanup (<c>SCUS_972.03 0x0028C144..0x0028C1B0</c>); returns true if loaded.</summary>
    public bool LoadCampaign(int slot = 0, bool isContinueAfterGameOver = false)
    {
        string path = SavePathForSlot(slot);
        if (!File.Exists(path)) return false;
        try
        {
            bool effectiveContinue = isContinueAfterGameOver || PendingContinueAfterGameOver;
            World.LoadFromBytes(File.ReadAllBytes(path));
            World.ApplyRetailLoadGameCleanup(effectiveContinue);
            PendingContinueAfterGameOver = false;
            if (Executable is { } exe) { World.SyncRetailArmNames(exe); World.SyncSandcraftPartStats(exe); }
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return false;
        }
    }

    /// <summary>Runtime BGM playback volume in decibels.</summary>
    public float BgmVolumeDb { get; set; } = -6f;

    /// <summary>Runtime SFX playback volume in decibels.</summary>
    public float SfxVolumeDb { get; set; } = -4f;

    /// <summary>Master audio mute flag respected by title, stage, and battle audio players.</summary>
    public bool AudioMuted { get; set; }

    /// <summary>
    /// Set when the console has just been switched on: the retail boot plays the opening movie before the title logo.
    /// The title clears it when it starts the movie, so a return to the title does not play it again.
    /// </summary>
    public bool BootMoviePending { get; set; }

    /// <summary>Effective BGM volume in decibels (muted to -80 dB when <see cref="AudioMuted"/> is true).</summary>
    public float EffectiveBgmVolumeDb => AudioMuted ? -80f : BgmVolumeDb;

    /// <summary>Effective SFX volume in decibels (muted to -80 dB when <see cref="AudioMuted"/> is true).</summary>
    public float EffectiveSfxVolumeDb => AudioMuted ? -80f : SfxVolumeDb;

    /// <summary>Effective BGM linear gain (0..1) for <see cref="Wol.Engine.Audio.AudioDirector"/>.</summary>
    public float EffectiveBgmVolumeLinear => AudioMuted ? 0f : Math.Clamp(Mathf.DbToLinear(BgmVolumeDb), 0f, 1f);

    /// <summary>Effective SFX linear gain (0..1) for <see cref="Wol.Engine.Audio.AudioDirector"/>.</summary>
    public float EffectiveSfxVolumeLinear => AudioMuted ? 0f : Math.Clamp(Mathf.DbToLinear(SfxVolumeDb), 0f, 1f);

    /// <summary>Number of save files (0..29) currently occupied.</summary>
    public int OccupiedSaveSlotCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < SaveSlotCount; i++) if (HasSaveInSlot(i)) count++;
            return count;
        }
    }

    /// <summary>Path of the automatic warp checkpoint save file.</summary>
    public string AutoSavePath => Path.Combine(GlobalRoot, "autosave.bin");

    /// <summary>Writes the current <see cref="World"/> state to <see cref="AutoSavePath"/>.</summary>
    public void AutoSave()
    {
        Directory.CreateDirectory(GlobalRoot);
        WriteAllBytesAtomic(AutoSavePath, World.SaveToBytes());
    }

    /// <summary>Restores <see cref="World"/> from <see cref="AutoSavePath"/> when present.</summary>
    public bool LoadAutoSave()
    {
        if (!File.Exists(AutoSavePath)) return false;
        try
        {
            World.LoadFromBytes(File.ReadAllBytes(AutoSavePath));
            World.ApplyRetailLoadGameCleanup(isContinueAfterGameOver: false);
            if (Executable is { } exe) { World.SyncRetailArmNames(exe); World.SyncSandcraftPartStats(exe); }
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return false;
        }
    }

    /// <summary>Returns the exact duration in seconds of BGM track <paramref name="trackIndex"/>.</summary>
    public double GetBgmTrackDuration(int trackIndex) => Bgm?.TrackLengthSeconds(trackIndex) ?? 0.0;

    /// <summary>Deletes the Memory Card save file in <paramref name="slot"/> (0..2), if present.</summary>
    public bool DeleteSaveSlot(int slot)
    {
        string path = SavePathForSlot(slot);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Copies a Memory Card save file from <paramref name="fromSlot"/> to <paramref name="toSlot"/>.</summary>
    public bool CopySaveSlot(int fromSlot, int toSlot)
    {
        string src = SavePathForSlot(fromSlot);
        string dst = SavePathForSlot(toSlot);
        if (string.Equals(src, dst, StringComparison.Ordinal) || !File.Exists(src)) return false;
        Directory.CreateDirectory(GlobalRoot);
        WriteAllBytesAtomic(dst, File.ReadAllBytes(src));
        return true;
    }

    public Wild3SaveSummary? ReadSaveSlotSummary(int slot = 0)
    {
        string path = SavePathForSlot(slot);
        if (!File.Exists(path)) return null;
        try { return Wild3World.ReadSaveSummary(File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return null; }
    }

    private static ImageTexture CreateRgbaTexture(int width, int height, byte[] rgba) =>
        ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba));

    /// <summary>A rectangle of a <c>SYS/SYS.BIN</c> sheet drawn in one of its 16-colour palettes.</summary>
    private readonly Dictionary<(int Block, int SheetW, int X, int Y, int W, int H, int Clut, bool Half), ImageTexture> _sysPictures = [];
    private ImageTexture? _continueBannerTex;

    public ImageTexture? LoadSysPicture(int blockIndex, int sheetWidth, (int X, int Y, int Width, int Height) rect, int clutBlock, bool secondHalf)
    {
        if (SysArchive is not { } sys) return null;
        var key = (blockIndex, sheetWidth, rect.X, rect.Y, rect.Width, rect.Height, clutBlock, secondHalf);
        if (_sysPictures.TryGetValue(key, out ImageTexture? held)) return held;
        ImageTexture? tex = LoadSysPicture(blockIndex, sheetWidth, rect, sys.Clut16(clutBlock, secondHalf));
        if (tex is not null) _sysPictures[key] = tex;
        return tex;
    }

    /// <summary>Cached retail <c>384×64</c> <c>CONTINUE?</c> Game Over banner stitched from <c>SYS/SYS.BIN</c> block 2.</summary>
    public ImageTexture? LoadContinueBannerTexture()
    {
        if (_continueBannerTex is not null) return _continueBannerTex;
        if (SysArchive is not { } sys) return null;
        return _continueBannerTex = CreateRgbaTexture(Wild3SysArchive.ContinueBannerWidth, Wild3SysArchive.ContinueBannerHeight, sys.DecodeContinueBannerRgba());
    }

    private readonly Dictionary<int, ImageTexture> _icons = [];

    /// <summary>One of the interface's 24 by 20 icons, from the executable, in SYS.BIN's icon palette.</summary>
    public ImageTexture? LoadInterfaceIcon(int index)
    {
        if (_icons.TryGetValue(index, out ImageTexture? held)) return held;
        if (SysArchive is not { } sys || Executable is not { } exe) return null;
        byte[] indexes = exe.Icon(index);
        if (indexes.Length == 0) return null;
        byte[] rgba = sys.ColourIndexes(indexes, Wild3SysArchive.IconPalette);
        if (rgba.Length == 0) return null;
        return _icons[index] = CreateRgbaTexture(Wild3Executable.IconWidth, Wild3Executable.IconHeight, rgba);
    }

    private readonly Dictionary<int, ImageTexture> _commandIcons = [];

    /// <summary>The command icons dimmed the way the retail dims the cross's unselected cells.</summary>
    private readonly Dictionary<int, ImageTexture> _dimmedCommandIcons = [];

    private readonly Dictionary<int, ImageTexture> _campTabIcons = [];

    /// <summary>
    /// One of the camp menu's page tab icons: 32 by 32, from the executable's tab icon table
    /// at <c>0x0030B690</c>, in SYS.BIN's icon palette.
    /// </summary>
    public ImageTexture? LoadCampTabIcon(int index)
    {
        if (_campTabIcons.TryGetValue(index, out ImageTexture? held)) return held;
        if (SysArchive is not { } sys || Executable is not { } exe) return null;
        byte[] indexes = exe.CampTabIcon(index);
        if (indexes.Length == 0) return null;
        byte[] rgba = sys.ColourIndexes(indexes, Wild3SysArchive.IconPalette);
        if (rgba.Length == 0) return null;
        return _campTabIcons[index] = CreateRgbaTexture(Wild3Executable.CampTabIconSize, Wild3Executable.CampTabIconSize, rgba);
    }

    /// <summary>One of the battle's 32 by 32 command icons, from the executable, in SYS.BIN's command palette.</summary>
    public ImageTexture? LoadCommandIcon(int index)
    {
        if (_commandIcons.TryGetValue(index, out ImageTexture? held)) return held;
        if (SysArchive is not { } sys || Executable is not { } exe) return null;
        byte[] indexes = exe.CommandIcon(index);
        if (indexes.Length == 0) return null;
        byte[] rgba = sys.ColourIndexes(indexes, Wild3SysArchive.CommandIconPalette);
        if (rgba.Length == 0) return null;
        return _commandIcons[index] = CreateRgbaTexture(Wild3Executable.CommandIconSize, Wild3Executable.CommandIconSize, rgba);
    }

    /// <summary>
    /// One of the battle's 32 by 32 command icons, dimmed the way the retail dims them.
    ///
    /// The retail's command cross (<c>SCUS_972.03 0x0011D390</c>) blends each cell's picture with a
    /// 12-bit tint under the GS **multiply** mode (<c>ori v1,v1,0x21</c> at <c>0x0011D8B8</c>), so
    /// an unselected cell's art is scaled down without being lifted toward the scene behind it.
    /// A Godot <c>Modulate</c> is an alpha blend, which lifts the dimmed cell instead, so the
    /// dimming has to be baked into the texture: the art's own colours are multiplied by
    /// <paramref name="factor"/> and its coverage is left alone.
    /// </summary>
    public ImageTexture? LoadDimmedCommandIcon(int index, float factor)
    {
        int key = (index + 1) * 1000 + Math.Clamp((int)(factor * 1000f), 0, 999);
        if (_dimmedCommandIcons.TryGetValue(key, out ImageTexture? held)) return held;
        if (SysArchive is not { } sys || Executable is not { } exe) return null;
        byte[] indexes = exe.CommandIcon(index);
        if (indexes.Length == 0) return null;
        byte[] rgba = sys.ColourIndexes(indexes, Wild3SysArchive.CommandIconPalette);
        if (rgba.Length == 0) return null;
        float k = Math.Clamp(factor, 0f, 1f);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = (byte)(rgba[i] * k);
            rgba[i + 1] = (byte)(rgba[i + 1] * k);
            rgba[i + 2] = (byte)(rgba[i + 2] * k);
        }
        return _dimmedCommandIcons[key] = CreateRgbaTexture(Wild3Executable.CommandIconSize, Wild3Executable.CommandIconSize, rgba);
    }

    /// <summary>A rectangle of one of <c>SYS/SYS.BIN</c>'s 4-bit sheets in <paramref name="palette"/>.</summary>
    public ImageTexture? LoadSysPicture(int blockIndex, int sheetWidth, (int X, int Y, int Width, int Height) rect, Color32[] palette)
    {
        if (SysArchive is not { } sys) return null;
        return CreateRgbaTexture(rect.Width, rect.Height, sys.DecodeRectRgba(blockIndex, sheetWidth, rect, palette));
    }

    /// <summary>One of the field's marks from <c>SYS/SYS.BIN</c>, drawn in <paramref name="colour"/> by its coverage.</summary>
    public ImageTexture? LoadSysMark((int X, int Y, int Width, int Height) rect, Color colour)
    {
        if (SysArchive is not { } sys) return null;
        byte[] coverage = sys.Coverage(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, rect, Wild3SysArchive.MarkSolid);
        var rgba = new byte[coverage.Length * 4];
        for (int i = 0; i < coverage.Length; i++)
        {
            rgba[i * 4] = (byte)(colour.R * 255f);
            rgba[i * 4 + 1] = (byte)(colour.G * 255f);
            rgba[i * 4 + 2] = (byte)(colour.B * 255f);
            rgba[i * 4 + 3] = coverage[i];
        }
        return CreateRgbaTexture(rect.Width, rect.Height, rgba);
    }

    /// <summary>Decodes one 4bpp UI sheet (e.g. block 2, 512x280 window frames) from <c>SYS/SYS.BIN</c>.</summary>
    public ImageTexture? LoadSysUiSheet(int blockIndex = 2, int width = 512, int paletteIndex = 0)
    {
        if (SysArchive is not { } sys) return null;
        byte[] rgba = sys.Decode4BppSheetRgba(blockIndex, width, paletteIndex);
        if (rgba.Length < width * 4) return null;
        return CreateRgbaTexture(width, rgba.Length / (width * 4), rgba);
    }

    /// <summary>Decodes the 256×256 retail 8bpp character texture sheet for Drifter <paramref name="drifterIndex"/> (0..3) from <c>SYS/SYS.BIN</c>.</summary>
    public ImageTexture? LoadDrifterTexture(int drifterIndex)
    {
        if (SysArchive is not { } sys) return null;
        byte[] rgba = sys.DecodeDrifterTextureRgba(drifterIndex);
        return rgba.Length >= 256 * 256 * 4 ? CreateRgbaTexture(256, 256, rgba) : null;
    }

    /// <summary>
    /// Decodes and caches the shared 256×256 retail 8bpp ARM weapon texture sheet (<c>SYS/SYS.BIN</c> block 11, palette 10)
    /// used by <c>TextureSlot 1</c> on Foot Drifters and <c>TextureSlot 2</c> on Horseback Drifters.
    /// </summary>
    public ImageTexture? LoadDrifterArmsTexture()
    {
        if (_drifterArmsTex is not null) return _drifterArmsTex;
        if (SysArchive is not { } sys) return null;
        byte[] rgba = sys.DecodeDrifterArmsTextureRgba();
        if (rgba.Length < 256 * 256 * 4) return null;
        _drifterArmsTex = CreateRgbaTexture(256, 256, rgba);
        return _drifterArmsTex;
    }

    /// <summary>
    /// Decodes and caches Drifter <paramref name="drifterIndex"/>'s retail 128×128 8bpp steed coat texture from
    /// <c>BTL/BTLANM.BIN</c> (<c>HeaderSlot 0/18/21/24</c>: Virginia snow-white, Jet chestnut, Clive dark bay w/ blaze, Gallows blue-black).
    /// </summary>
    public ImageTexture? LoadDrifterHorseTexture(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return null;
        if (_drifterHorseTex[drifterIndex] is { } cached) return cached;
        if (BattleEffects is not { } eff) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        if (eff.DecodeDrifterHorseTexture(stream, drifterIndex) is not { } tex) return null;
        ImageTexture imgTex = CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels);
        _drifterHorseTex[drifterIndex] = imgTex;
        return imgTex;
    }

    /// <summary>
    /// Loads the retail 256×256 16-frame 4×4 fireball/explosion 8bpp sprite sheet from <c>BTL/BTLANM.BIN</c> Slice 0
    /// slots <c>202</c> (CLUT) + <c>203</c> (LZSS pixels), paired with billboard sprite bank slot <c>204</c>.
    /// </summary>
    public ImageTexture? LoadBattleFireballSheet()
    {
        if (_battleFireballTex is not null) return _battleFireballTex;
        if (BattleEffects is not { } eff) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        if (eff.DecodeBattleFireballSheet(stream) is not { } tex) return null;
        _battleFireballTex = CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels);
        return _battleFireballTex;
    }

    /// <summary>Loads the retail composite colored 256×256 overhead Battle Status Icons sheet (<c>BTL/BTLANM.BIN</c> Slot <c>9</c> + Bank <c>[199]</c>).</summary>
    public ImageTexture? LoadBattleStatusIconSheet()
    {
        if (_battleStatusIconTex is not null) return _battleStatusIconTex;
        if (BattleEffects is not { } eff) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        if (eff.DecodeBattleStatusIconSheet(stream) is not { } tex) return null;
        _battleStatusIconTex = CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels);
        return _battleStatusIconTex;
    }

    /// <summary>Loads the retail 256×256 4bpp Guard Shield / Muzzle Flash / Bullet Tracer sheet (<c>BTL/BTLANM.BIN</c> Slot <c>6</c> + Bank <c>[198]</c>).</summary>
    public ImageTexture? LoadBattleGuardMuzzleSheet() =>
        _battleGuardMuzzleTex ??= Load4BppBattleEffectSheet(Wild3BattleEffectArchive.BattleGuardMuzzleSlot);

    /// <summary>Loads the retail 256×256 4bpp 16-frame Gunsmoke / Dust sheet (<c>BTL/BTLANM.BIN</c> Slot <c>15</c> + Bank <c>[200]</c>).</summary>
    public ImageTexture? LoadBattleGunsmokeSheet() =>
        _battleGunsmokeTex ??= Load4BppBattleEffectSheet(Wild3BattleEffectArchive.BattleGunsmokeSlot);

    /// <summary>Loads the retail 256×256 4bpp 8-frame Blazing Fire Pillar sheet (<c>BTL/BTLANM.BIN</c> Slot <c>27</c> + Bank <c>[201]</c>).</summary>
    public ImageTexture? LoadBattleFirePillarSheet() =>
        _battleFirePillarTex ??= Load4BppBattleEffectSheet(Wild3BattleEffectArchive.BattleFirePillarSlot);

    /// <summary>Loads the retail 256×256 8bpp Battle Glow / Light Aura sheet (<c>BTL/BTLANM.BIN</c> Slice 0 Slot <c>3</c>).</summary>
    public ImageTexture? LoadBattleGlowLightSheet() =>
        _battleGlowLightTex ??= Load8BppBattleEffectSheet(Wild3BattleEffectArchive.BattleGlowLightSlot, luminanceAlpha: true);

    /// <summary>Loads the retail 256×256 8bpp Battle Sky / Ice / Water VFX sheet (<c>BTL/BTLANM.BIN</c> Slice 0 Slot <c>12</c>).</summary>
    public ImageTexture? LoadBattleSkyIceSheet() =>
        _battleSkyIceTex ??= Load8BppBattleEffectSheet(Wild3BattleEffectArchive.BattleSkyIceSlot, luminanceAlpha: true);

    private ImageTexture? Load8BppBattleEffectSheet(int headerSlot, bool luminanceAlpha)
    {
        if (BattleEffects is not { } eff) return null;
        int entryIdx = -1;
        for (int i = 0; i < eff.Textures.Count; i++)
            if (eff.Textures[i].HeaderSlot == headerSlot) { entryIdx = i; break; }
        if (entryIdx < 0) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        if (eff.DecodeTexture(stream, entryIdx) is not { } tex) return null;
        byte[] rgba = tex.RgbaPixels;
        if (luminanceAlpha)
        {
            rgba = (byte[])rgba.Clone();
            for (int i = 0; i < rgba.Length; i += 4)
            {
                int luma = Math.Max(rgba[i], Math.Max(rgba[i + 1], rgba[i + 2]));
                rgba[i + 3] = (byte)Math.Clamp(luma * 3 / 2, 0, 255);
            }
        }
        return CreateRgbaTexture(tex.Width, tex.Height, rgba);
    }

    /// <summary>
    /// Loads one of the four 128×128 8bpp system overlay/sketch sheets from <c>SYS/SYS.BIN</c>
    /// (<see cref="Wild3SysArchive.GrainNoiseBlock"/>, <see cref="Wild3SysArchive.ToonRampBlock"/>,
    /// <see cref="Wild3SysArchive.SketchMaskBlock"/>, <see cref="Wild3SysArchive.HalftoneSketchBlock"/>).
    /// </summary>
    /// <summary>
    /// Decodes and caches one retail 24×20 RGBA8 inline UI icon (<paramref name="iconIndex"/> in <c>0..327</c>) from
    /// <c>SCUS_972.03 0x0030B690</c> paired with <c>SYS/SYS.BIN</c> palette 17.
    /// </summary>
    public ImageTexture? LoadInlineUiIconTexture(int iconIndex) => LoadInterfaceIcon(iconIndex);

    /// <summary>
    /// Decodes and caches one retail 56×24 RGBA8 DualShock 2 button prompt (<paramref name="button"/>) from
    /// <c>SCUS_972.03 0x00331D90</c> paired with <c>SYS/SYS.BIN</c> palette 22.
    /// </summary>
    public ImageTexture? LoadButtonPromptTexture(Wild3ButtonPrompt button) => LoadButtonPromptTexture((int)button);

    /// <summary>
    /// Decodes and caches one retail 56×24 RGBA8 DualShock 2 button prompt (<paramref name="promptIndex"/> in <c>0..70</c>)
    /// from <c>SCUS_972.03 0x00331D90</c> paired with <c>SYS/SYS.BIN</c> palette 22.
    /// </summary>
    public ImageTexture? LoadButtonPromptTexture(int promptIndex)
    {
        if (promptIndex < 0 || promptIndex >= Wild3Executable.ButtonPromptCount) return null;
        if (_buttonPrompts.TryGetValue(promptIndex, out ImageTexture? cached)) return cached;
        ImageTexture? tex = null;
        if (Executable is { } exe && SysArchive is { } sys
            && exe.DecodeButtonPrompt(sys, promptIndex) is { Length: > 0 } rgba)
            tex = CreateRgbaTexture(Wild3Executable.ButtonPromptWidth, Wild3Executable.ButtonPromptHeight, rgba);
        _buttonPrompts[promptIndex] = tex;
        return tex;
    }

    public ImageTexture? LoadSystemOverlaySheet(int blockIndex)
    {
        if (_sysOverlaySheets.TryGetValue(blockIndex, out ImageTexture? cached)) return cached;
        if (SysArchive is not { } sys) return null;
        if (blockIndex < Wild3SysArchive.GrainNoiseBlock || blockIndex > Wild3SysArchive.HalftoneSketchBlock) return null;
        byte[] rgba = sys.DecodeSystemOverlaySheetRgba(blockIndex);
        ImageTexture tex = CreateRgbaTexture(Wild3SysArchive.OverlaySheetSize, Wild3SysArchive.OverlaySheetSize, rgba);
        _sysOverlaySheets[blockIndex] = tex;
        return tex;
    }

    private ImageTexture? Load4BppBattleEffectSheet(int headerSlot)
    {
        if (BattleEffects is not { } eff) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        return eff.Decode4BppBattleSheet(stream, headerSlot, 0) is { } tex
            ? CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels)
            : null;
    }

    /// <summary>Reads and caches the retail 60Hz timing/SFX cue metadata for battle-effect overlay slot <paramref name="odtIndex"/> (<c>0..191</c>) from <c>BTL/BTLOVR.BIN</c>.</summary>
    public Wild3BattleOverlayCue? LoadBattleOverlayCue(int odtIndex)
    {
        if (odtIndex < 0 || odtIndex >= Wild3BattleOverlayArchive.Count) return null;
        if (_battleOverlayCueCache.TryGetValue(odtIndex, out Wild3BattleOverlayCue? cached)) return cached;
        if (BattleOverlays is not { } ovr) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleOverlayArchive.File);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        Wild3BattleOverlayCue? cue = ovr.ReadCue(stream, odtIndex);
        _battleOverlayCueCache[odtIndex] = cue;
        return cue;
    }

    /// <summary>Reads and caches the retail <c>BTL/BTLDMEP.BIN</c> program metadata for battle map <paramref name="mapId"/> (<c>0..76</c>).</summary>
    public Wild3BattleMapProgramInfo? LoadBattleMapProgram(int mapId)
    {
        if (mapId < 0 || mapId >= Wild3BattleMapProgramArchive.Count) return null;
        if (_battleMapProgramInfoCache.TryGetValue(mapId, out Wild3BattleMapProgramInfo? cached)) return cached;
        if (BattleMapPrograms is not { } archive) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleMapProgramArchive.File);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        Wild3BattleMapProgramInfo info = archive.ReadInfo(stream, mapId, Executable);
        _battleMapProgramInfoCache[mapId] = info;
        return info;
    }

    /// <summary>Returns the retail <c>SCUS_972.03 0x00170E70</c> GS <c>FOGCOL</c> preset for battle map <paramref name="mapId"/> (<c>0..71</c>).</summary>
    public Wild3BattleMapFog LoadBattleMapFog(int mapId) =>
        Executable?.BattleMapFog(mapId) ?? Wild3BattleMapFog.Disabled;

    /// <summary>Loads one shared retail battle VFX billboard sprite animation bank from <c>BTL/BTLANM.BIN</c> Slice 0 (<c>[197..201, 204]</c>).</summary>
    public Wild3SpriteAnimBank? LoadBattleSpriteAnimBank(int slot)
    {
        if (_battleSpriteBanks.TryGetValue(slot, out Wild3SpriteAnimBank? cached)) return cached;
        if (BattleEffects is not { } eff) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        Wild3SpriteAnimBank? bank = eff.DecodeBattleSpriteAnimBank(stream, slot);
        _battleSpriteBanks[slot] = bank;
        return bank;
    }

    /// <summary>
    /// Loads the 4 retail 64×64 8bpp Battle Treasure Chest textures (<c>BTL/BTLANM.BIN</c> Slice 0 <c>[178..185]</c>)
    /// and builds all skeletal animation frames of the 15-bone, 61-frame 2-surface 3D Battle Treasure Chest (<c>[186..190]</c>).
    /// </summary>
    public ArrayMesh[] LoadBattleTreasureChestFrames()
    {
        if (_battleChestFrames is not null) return _battleChestFrames;
        if (BattleEffects is not { } eff) return [];
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(path)) return [];
        using FileStream stream = File.OpenRead(path);

        StandardMaterial3D? bodyMat = null;
        StandardMaterial3D? frontMat = null;
        if (eff.DecodeBattleChestTexture(stream, 0) is { } t0)
        {
            _battleChestTex[0] = CreateRgbaTexture(t0.Width, t0.Height, t0.RgbaPixels);
            bodyMat = CreateDrifterSurfaceMaterial(_battleChestTex[0]);
        }
        if (eff.DecodeBattleChestTexture(stream, 2) is { } t2)
        {
            _battleChestTex[2] = CreateRgbaTexture(t2.Width, t2.Height, t2.RgbaPixels);
            frontMat = CreateDrifterSurfaceMaterial(_battleChestTex[2]);
        }
        Wild3MonsterMesh[] decoded = Wild3MonsterArchive.DecodeBattleTreasureChestClip(stream, sampleCount: 12);
        if (decoded.Length == 0) { _battleChestFrames = []; return []; }
        var frames = new ArrayMesh[decoded.Length];
        for (int i = 0; i < decoded.Length; i++)
            frames[i] = BuildDrifterArrayMesh(decoded[i], bodyMat, frontMat ?? bodyMat);
        _battleChestFrames = frames;
        return frames;
    }

    /// <summary>
    /// Samples one live 60Hz pulsing UI accent color directly from <c>SCUS_972.03 0x00403390</c> (45-channel
    /// <c>SYS/SYS.BIN</c> block 2 palette-cycling table, 96-frame cycle).
    /// </summary>
    public Color SampleUiShimmerColor(int frameIndex, int subPalette = 8, int colorOffset = 10)
    {
        if (Executable is not { UiPaletteAnimChannels.Count: > 0 } exe)
            return new Color(0.55f, 0.85f, 0.96f);
        int targetColor = Math.Clamp(subPalette, 8, 10) * 16 + Math.Clamp(colorOffset, 1, 15);
        foreach (Wild3PaletteAnimChannel ch in exe.UiPaletteAnimChannels)
        {
            if (ch.ColorIndex == targetColor)
            {
                (_, byte r, byte g, byte b) = Wild3Map.SamplePaletteAnimChannel(ch, frameIndex);
                return new Color(r / 255f, g / 255f, b / 255f, 1f);
            }
        }
        (_, byte r0, byte g0, byte b0) = Wild3Map.SamplePaletteAnimChannel(exe.UiPaletteAnimChannels[0], frameIndex);
        return new Color(r0 / 255f, g0 / 255f, b0 / 255f, 1f);
    }

    /// <summary>
    /// Decodes and caches all 16 retail 64×64 RGBA8 facial expression &amp; eye-blink tiles for Drifter
    /// <paramref name="drifterIndex"/> (<c>0=Virginia, 1=Jet, 2=Clive, 3=Gallows</c>) from
    /// <c>SCUS_972.03 0x00349640..0x00389640</c> paired with <c>SYS/SYS.BIN</c> palettes 6–9.
    /// </summary>
    public Image?[] LoadDrifterFacialTiles(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        if (_drifterFacialTiles[drifterIndex] is { } cached) return cached;
        if (Executable is not { } exe || SysArchive is not { } sys) return [];
        var tiles = new Image?[Wild3Executable.DrifterFacialTileCount];
        for (int t = 0; t < Wild3Executable.DrifterFacialTileCount; t++)
        {
            if (exe.DecodeDrifterFacialTile(sys, drifterIndex, t) is { Length: 64 * 64 * 4 } rgba)
                tiles[t] = Image.CreateFromData(64, 64, false, Image.Format.Rgba8, rgba);
        }
        _drifterFacialTiles[drifterIndex] = tiles;
        return tiles;
    }

    /// <summary>Loads one crisp 64×64 Drifter anime face portrait from <c>SYS/SYS.BIN</c> blocks 7–10 (palettes 6–9, CSM1-unswizzled).</summary>
    public AtlasTexture? LoadPortraitTile(int slot)
    {
        int s = Math.Max(0, slot);
        if (LoadDrifterTexture(s % 4) is { } drifterSheet)
            return new AtlasTexture { Atlas = drifterSheet, Region = new Rect2(0, 0, 64, 64) };
        if (LoadSysUiSheet(2, 512, 0) is not { } sheet) return null;
        int cell = Math.Min(64, Math.Min(sheet.GetWidth() / 4, sheet.GetHeight() / 4));
        return new AtlasTexture { Atlas = sheet, Region = new Rect2((s % 4) * cell, ((s / 4) % 4) * cell, cell, cell) };
    }

    /// <summary>Decodes the retail texture sheet for monster <paramref name="monsterId"/> from <c>BTL/BTLMON.BIN</c>.</summary>
    public ImageTexture? LoadMonsterTexture(int monsterId)
    {
        if (Monsters is not { } monsters || !File.Exists(MonsterPath)) return null;
        using FileStream stream = File.OpenRead(MonsterPath);
        return monsters.DecodeTexture(stream, monsterId) is { } tex
            ? CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels)
            : null;
    }

    /// <summary>Decodes the retail combat stats for monster <paramref name="monsterId"/> from <c>BTL/BTLMON.BIN</c> sub-block 7.</summary>
    public Wild3MonsterStats? LoadMonsterStats(int monsterId)
    {
        if (Monsters is not { } monsters || !File.Exists(MonsterPath)) return null;
        using FileStream stream = File.OpenRead(MonsterPath);
        return monsters.DecodeStats(stream, monsterId);
    }

    /// <summary>Decodes all active retail forms (0..3, <c>0x8B0</c> stride) of <paramref name="monsterId"/> from <c>BTL/BTLMON.BIN</c>.</summary>
    public IReadOnlyList<Wild3MonsterStats> LoadMonsterForms(int monsterId)
    {
        if (Monsters is not { } monsters || !File.Exists(MonsterPath)) return [];
        using FileStream stream = File.OpenRead(MonsterPath);
        return monsters.DecodeAllForms(stream, monsterId);
    }

    private byte[]? _cachedStgOutBytes;

    private byte[]? _cachedStgObjBytes;

    /// <summary>Decodes entry <paramref name="index"/> (0..255) from <c>STG/STGOUT.BIN</c> into a Godot 3D <see cref="ArrayMesh"/>.</summary>
    public ArrayMesh? LoadFieldModelMesh(int index)
    {
        if (FieldModels is not { } fm) return null;
        if (_cachedStgOutBytes is null)
        {
            string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3FieldModelArchive.FieldOutFile);
            if (!File.Exists(path)) return null;
            _cachedStgOutBytes = File.ReadAllBytes(path);
        }
        if (fm.DecodeOutModelMesh(_cachedStgOutBytes, index) is not { TriangleCount: > 0 } m) return null;
        return BuildStageArrayMesh(m);
    }

    private readonly Dictionary<int, IReadOnlyList<Wild3BattleCameraShot>> _battleCameraCache = [];

    /// <summary>Decodes the retail battle camera rail shots for choreography set <paramref name="setIndex"/> from <c>STG/BTLKAR.BIN</c>.</summary>
    public IReadOnlyList<Wild3BattleCameraShot> LoadBattleCameraShots(int setIndex)
    {
        if (BattleArenas is not { CameraSetCount: > 0 } arenas) return [];
        int idx = Math.Abs(setIndex) % arenas.CameraSetCount;
        if (_battleCameraCache.TryGetValue(idx, out IReadOnlyList<Wild3BattleCameraShot>? cached)) return cached;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.ArenaFile);
        if (!File.Exists(path)) return [];
        using FileStream stream = File.OpenRead(path);
        IReadOnlyList<Wild3BattleCameraShot> shots = arenas.DecodeCameraShots(stream, idx);
        _battleCameraCache[idx] = shots;
        return shots;
    }

    private ImageTexture? LoadBattleEffectArchiveTexture(Wild3BattleEffectArchive? archive, string relFile, int textureIndex)
    {
        if (archive is not { Textures.Count: > 0 }) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, relFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        return archive.DecodeTexture(stream, Math.Abs(textureIndex) % archive.Textures.Count) is { } tex
            ? CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels)
            : null;
    }

    private Wild3AnimationTrack? LoadAnimationTrack(Wild3AnimationArchive? archive, string relFile, int pairIndex)
    {
        if (archive is null || pairIndex < 0 || pairIndex >= archive.Pairs.Count) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, relFile);
        if (!File.Exists(path)) return null;
        using FileStream fs = File.OpenRead(path);
        return archive.DecodeTrack(fs, pairIndex);
    }

    /// <summary>Decodes one <c>213/ANM</c> skeletal animation header from <c>STG/STGANM.BIN</c>.</summary>
    public Wild3AnimationTrack? LoadStageAnimationTrack(int pairIndex) =>
        LoadAnimationTrack(StageAnimations, Wild3AnimationArchive.StageAnimFile, pairIndex);

    /// <summary>Decodes one <c>213/ANM</c> skeletal animation header from <c>STG/OUTANM.BIN</c>.</summary>
    public Wild3AnimationTrack? LoadOverworldAnimationTrack(int pairIndex) =>
        LoadAnimationTrack(OverworldAnimations, Wild3AnimationArchive.OverworldAnimFile, pairIndex);

    /// <summary>Decodes one Guardian/Medium 8bpp texture sheet from <c>BTL/BTLDMED.BIN</c>.</summary>
    public ImageTexture? LoadGuardianTexture(int textureIndex = 0) =>
        LoadBattleEffectArchiveTexture(GuardianEffects, Wild3BattleEffectArchive.GuardianFile, textureIndex);

    /// <summary>Decodes one battle VFX/Arcana 8bpp texture sheet from <c>BTL/BTLANM.BIN</c>.</summary>
    public ImageTexture? LoadBattleEffectTexture(int textureIndex = 0) =>
        LoadBattleEffectArchiveTexture(BattleEffects, Wild3BattleEffectArchive.BattleEffectFile, textureIndex);

    private readonly Dictionary<int, Wild3BattleMap?> _battleMaps = [];
    private readonly Dictionary<int, IReadOnlyList<Wild3StageTexture>> _battleMapTextures = [];

    /// <summary>
    /// Samples the retail Filgaia Overworld <c>"215"</c> collision walkmesh (<c>STG/STGOUT.BIN sub[6]</c>, 103,158
    /// triangles) at PS2 coordinates (<paramref name="worldX"/>, <paramref name="worldZ"/>) in <c>0..25600</c>.
    /// </summary>
    public Wild3OverworldTerrainSample SampleOverworldTerrain(float worldX, float worldZ)
    {
        if (FieldModels is not { } fm) return Wild3OverworldTerrainSample.Missing;
        if (_cachedStgOutBytes is null)
        {
            string outPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3FieldModelArchive.FieldOutFile);
            if (!File.Exists(outPath)) return Wild3OverworldTerrainSample.Missing;
            _cachedStgOutBytes = File.ReadAllBytes(outPath);
        }
        return fm.SampleOverworldTerrain(_cachedStgOutBytes, worldX, worldZ);
    }

    /// <summary>
    /// Samples the retail Filgaia Overworld collision triangle terrain attribute word (<c>STG/STGOUT.BIN sub[6]</c>
    /// <c>"215"</c> walkmesh, <c>SCUS_972.03 0x13B5F4</c>) at PS2 coordinates (<paramref name="worldX"/>,
    /// <paramref name="worldZ"/>) in <c>0..25600</c>.
    /// </summary>
    public ushort SampleOverworldTerrainAttribute(float worldX, float worldZ) =>
        SampleOverworldTerrain(worldX, worldZ).Attribute;

    /// <summary>
    /// Reads only the 8bpp CSM1 textures of battle map <paramref name="map"/> from <c>BTL/BTLDMED.BIN</c> (used by
    /// texture-only aerial arenas such as Lombardia Map 11 <c>batldrnv.bin</c>).
    /// </summary>
    public IReadOnlyList<Wild3StageTexture> LoadBattleMapTextures(int map)
    {
        if (_battleMapTextures.TryGetValue(map, out IReadOnlyList<Wild3StageTexture>? cached)) return cached;
        IReadOnlyList<Wild3StageTexture> read = [];
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleMap.File);
        if (Executable?.BattleMapSectors(map) is { } sectors && File.Exists(path))
        {
            using FileStream stream = File.OpenRead(path);
            try { read = Wild3BattleMap.ReadTextures(stream, sectors); }
            catch (InvalidDataException) { read = []; }
        }
        _battleMapTextures[map] = read;
        return read;
    }

    /// <summary>
    /// Reads battle map <paramref name="map"/> from <c>BTL/BTLDMED.BIN</c>, through the executable's sector table; null
    /// when the table names no such map or the map holds no model.
    /// </summary>
    public Wild3BattleMap? LoadBattleMap(int map)
    {
        if (_battleMaps.TryGetValue(map, out Wild3BattleMap? cached)) return cached;
        Wild3BattleMap? read = null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleMap.File);
        if (Executable?.BattleMapSectors(map) is { } sectors && File.Exists(path))
        {
            using FileStream stream = File.OpenRead(path);
            try { read = Wild3BattleMap.Read(stream, sectors); }
            catch (InvalidDataException) { read = null; }
        }
        _battleMaps[map] = read;
        return read;
    }

    /// <summary>Decodes one 256x256 8bpp texture sheet (0..3) from <c>BTL/BTLODT.BIN</c>.</summary>
    public ImageTexture? LoadBattleObjectTexture(int sheetIndex)
    {
        if (BattleArenas is not { } arenas) return null;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.BattleObjectFile);
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        return arenas.DecodeBattleObjectTexture(stream, sheetIndex) is { } tex
            ? CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels)
            : null;
    }

    private byte[]? LoadStageObjectBytes()
    {
        if (_cachedStgObjBytes is not null) return _cachedStgObjBytes;
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3FieldModelArchive.FieldObjFile);
        return File.Exists(path) ? (_cachedStgObjBytes = File.ReadAllBytes(path)) : null;
    }

    /// <summary>Decodes shared field object 256x256 texture sheet <paramref name="sheetIndex"/> (0 or 1) from <c>STG/STGOBJ.BIN</c>.</summary>
    public ImageTexture? LoadStageObjectTexture(int sheetIndex, int paletteIndex = 0)
    {
        if (FieldModels is not { } fm || SysArchive is not { PaletteBytes.Length: >= 1024 } sys || LoadStageObjectBytes() is not { } bytes)
            return null;
        int palOff = (Math.Abs(paletteIndex) * 1024) % Math.Max(1024, sys.PaletteBytes.Length - 1023);
        return fm.DecodeStageObjectTexture(bytes, sys.PaletteBytes.AsSpan(palOff, 1024), sheetIndex) is { } tex
            ? CreateRgbaTexture(tex.Width, tex.Height, tex.RgbaPixels)
            : null;
    }

    /// <summary>Decodes entry <paramref name="index"/> from <c>STG/STGOBJ.BIN</c> into a Godot 3D <see cref="ArrayMesh"/>.</summary>
    public ArrayMesh? LoadStageObjectMesh(int index)
    {
        if (FieldModels is not { } fm || LoadStageObjectBytes() is not { } bytes) return null;
        if (fm.DecodeStageObjectMesh(bytes, index) is not { TriangleCount: > 0 } m) return null;
        return BuildStageArrayMesh(m);
    }

    private static ArrayMesh BuildStageArrayMesh(Wild3StageMesh m)
    {
        var positions = new Vector3[m.Corners.Count];
        var normals = new Vector3[m.Corners.Count];
        var colors = new Color[m.Corners.Count];
        var uvs = new Vector2[m.Corners.Count];
        for (int i = 0; i < m.Corners.Count; i++)
        {
            Wild3StageMesh.Corner c = m.Corners[i];
            positions[i] = new Vector3(c.Place.X, c.Place.Y, c.Place.Z);
            colors[i] = new Color(
                Math.Clamp(c.Colour.X / Wild3StageMesh.ColourWhole, 0f, 1f),
                Math.Clamp(c.Colour.Y / Wild3StageMesh.ColourWhole, 0f, 1f),
                Math.Clamp(c.Colour.Z / Wild3StageMesh.ColourWhole, 0f, 1f),
                Math.Clamp(c.Colour.W / Wild3StageMesh.ColourWhole, 0f, 1f));
            uvs[i] = new Vector2(c.Texture.X, c.Texture.Y);
        }
        var indices = new int[m.Triangles.Count];
        for (int i = 0; i < m.Triangles.Count; i++) indices[i] = m.Triangles[i];
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            int a = indices[t], b = indices[t + 1], c = indices[t + 2];
            if ((uint)a >= (uint)positions.Length || (uint)b >= (uint)positions.Length || (uint)c >= (uint)positions.Length) continue;
            Vector3 n = (positions[b] - positions[a]).Cross(positions[c] - positions[a]);
            if (n.Y < 0f)
            {
                (indices[t + 1], indices[t + 2]) = (c, b);
                n = -n;
            }
            normals[a] += n;
            normals[b] += n;
            normals[c] += n;
        }
        for (int i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() > 1e-6f ? normals[i].Normalized() : Vector3.Up;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Builds a Godot 3D <see cref="ArrayMesh"/> for monster <paramref name="monsterId"/> from <c>BTL/BTLMON.BIN</c> sub-block 14, textured with sub-blocks 5–6.</summary>
    private readonly ArrayMesh?[] _drifterMeshes = new ArrayMesh?[4];
    private ArrayMesh? _virginiaSeatedMesh;
    private readonly Dictionary<(int, int, int, int, int, int), ArrayMesh> _sliceNpcMeshes = new();
    private readonly Dictionary<(int, int, int, int, int, int), ArrayMesh[]> _sliceNpcFrames = new();
    private readonly Dictionary<(int Slice, int Texture), ImageTexture?> _sliceTextures = new();
    private readonly ArrayMesh[]?[] _drifterWalkFrames = new ArrayMesh[]?[4];
    private readonly ArrayMesh[]?[] _drifterIdleFrames = new ArrayMesh[]?[4];
    private readonly ArrayMesh[]?[] _drifterRunFrames = new ArrayMesh[]?[4];
    private readonly ArrayMesh[]?[,] _drifterBattleClips = new ArrayMesh[]?[4, 18];
    private readonly ArrayMesh[]?[,] _drifterHorsebackClips = new ArrayMesh[]?[4, 11];
    private ImageTexture? _drifterArmsTex;
    private StandardMaterial3D? _drifterArmsMat;
    private readonly ImageTexture?[] _drifterHorseTex = new ImageTexture?[4];
    private readonly StandardMaterial3D?[] _drifterHorseMat = new StandardMaterial3D?[4];
    private ImageTexture? _battleFireballTex;
    private ImageTexture? _battleStatusIconTex;
    private ImageTexture? _battleGuardMuzzleTex;
    private ImageTexture? _battleGunsmokeTex;
    private ImageTexture? _battleFirePillarTex;
    private ImageTexture? _battleGlowLightTex;
    private ImageTexture? _battleSkyIceTex;
    private readonly Dictionary<int, ImageTexture?> _sysOverlaySheets = [];
    private readonly Dictionary<int, ImageTexture?> _buttonPrompts = [];
    private Shader? _celSketchShader;
    private Shader? _celSketchAlphaShader;
    private ShaderMaterial? _celSketchPass;

    /// <summary>Whether Wild Arms 3's retail <c>SYS/SYS.BIN</c> blocks 4 &amp; 6 halftone cross-hatch cel-sketch shader pass is active.</summary>
    public bool HasRetailCelSketchShader => _celSketchPass is not null;

    private const string RetailCelSketchShaderCode = """
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

uniform sampler2D halftone_tex : source_color, filter_linear, repeat_enable;
uniform sampler2D toon_tex : source_color, filter_linear, repeat_enable;
uniform vec3 ink_color : source_color = vec3(0.10, 0.07, 0.05);
uniform float hatch_strength = 0.36;
uniform float rim_ink_strength = 0.48;

void fragment() {
    vec3 n = normalize(NORMAL);
    if (!FRONT_FACING) {
        n = -n;
    }
    vec3 key_dir = normalize(vec3(0.32, 0.78, 0.54));
    float ndotl = dot(n, key_dir);
    float shadow_band = smoothstep(0.20, -0.22, ndotl);
    vec2 screen_tile = FRAGCOORD.xy / 96.0;
    vec3 hatch_rgb = texture(halftone_tex, screen_tile).rgb;
    float hatch_ink = clamp((1.0 - dot(hatch_rgb, vec3(0.3333))) * 1.80, 0.0, 1.0);
    float toon_grain = texture(toon_tex, screen_tile * 0.75).r;
    float sketch_alpha = shadow_band * mix(0.12, hatch_ink, 0.85) * mix(0.88, 1.12, toon_grain) * hatch_strength;
    float ndotv = abs(dot(n, normalize(VIEW)));
    float contour = smoothstep(0.24, 0.06, ndotv) * rim_ink_strength;
    ALBEDO = ink_color;
    ALPHA = clamp(max(sketch_alpha, contour), 0.0, 0.78);
}
""";

    private const string RetailCelSketchAlphaShaderCode = """
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

uniform sampler2D mask_tex : source_color, filter_linear;
uniform sampler2D halftone_tex : source_color, filter_linear, repeat_enable;
uniform sampler2D toon_tex : source_color, filter_linear, repeat_enable;
uniform vec3 ink_color : source_color = vec3(0.10, 0.07, 0.05);
uniform float hatch_strength = 0.36;
uniform float rim_ink_strength = 0.48;

void fragment() {
    if (texture(mask_tex, UV).a < 0.25) {
        discard;
    }
    vec3 n = normalize(NORMAL);
    if (!FRONT_FACING) {
        n = -n;
    }
    vec3 key_dir = normalize(vec3(0.32, 0.78, 0.54));
    float ndotl = dot(n, key_dir);
    float shadow_band = smoothstep(0.20, -0.22, ndotl);
    vec2 screen_tile = FRAGCOORD.xy / 96.0;
    vec3 hatch_rgb = texture(halftone_tex, screen_tile).rgb;
    float hatch_ink = clamp((1.0 - dot(hatch_rgb, vec3(0.3333))) * 1.80, 0.0, 1.0);
    float toon_grain = texture(toon_tex, screen_tile * 0.75).r;
    float sketch_alpha = shadow_band * mix(0.12, hatch_ink, 0.85) * mix(0.88, 1.12, toon_grain) * hatch_strength;
    float ndotv = abs(dot(n, normalize(VIEW)));
    float contour = smoothstep(0.24, 0.06, ndotv) * rim_ink_strength;
    ALBEDO = ink_color;
    ALPHA = clamp(max(sketch_alpha, contour), 0.0, 0.78);
}
""";

    /// <summary>
    /// Returns the shared Wild Arms 3 PS2 halftone cross-hatch cel-sketch &amp; anime contour <see cref="ShaderMaterial"/>
    /// driven by retail <c>SYS/SYS.BIN</c> Block 4 (<c>0x001606A4</c>) and Block 6 (<c>0x001606D0</c>).
    /// </summary>
    public ShaderMaterial? GetRetailCelSketchPass(Texture2D? alphaMaskTexture = null)
    {
        ImageTexture? halftone = LoadSystemOverlaySheet(Wild3SysArchive.HalftoneSketchBlock);
        ImageTexture? toon = LoadSystemOverlaySheet(Wild3SysArchive.ToonRampBlock);
        if (halftone is null || toon is null) return null;
        if (alphaMaskTexture is not null)
        {
            _celSketchAlphaShader ??= new Shader { Code = RetailCelSketchAlphaShaderCode };
            var masked = new ShaderMaterial { Shader = _celSketchAlphaShader };
            masked.SetShaderParameter("mask_tex", alphaMaskTexture);
            masked.SetShaderParameter("halftone_tex", halftone);
            masked.SetShaderParameter("toon_tex", toon);
            return masked;
        }
        if (_celSketchPass is not null) return _celSketchPass;
        _celSketchShader ??= new Shader { Code = RetailCelSketchShaderCode };
        _celSketchPass = new ShaderMaterial { Shader = _celSketchShader };
        _celSketchPass.SetShaderParameter("halftone_tex", halftone);
        _celSketchPass.SetShaderParameter("toon_tex", toon);
        return _celSketchPass;
    }
    private readonly Dictionary<int, Wild3SpriteAnimBank?> _battleSpriteBanks = [];
    private readonly Dictionary<int, Wild3BattleOverlayCue?> _battleOverlayCueCache = [];
    private readonly Dictionary<int, Wild3BattleMapProgramInfo?> _battleMapProgramInfoCache = [];
    private readonly ImageTexture?[] _battleChestTex = new ImageTexture?[4];
    private ArrayMesh[]? _battleChestFrames;
    private readonly Image?[]?[] _drifterFacialTiles = new Image?[]?[4];
    private readonly Dictionary<(int MonsterId, int AnimId), ArrayMesh[]> _monsterAnimIdFrames = [];
    private StandardMaterial3D? _softShadowMat;
    private readonly ArrayMesh[]?[] _guardianSummonFrames = new ArrayMesh[]?[12];
    private readonly ArrayMesh[]?[] _drifterToolFrames = new ArrayMesh[]?[4];
    private readonly Dictionary<(int Drifter, int AnimId), ArrayMesh[]> _drifterStageAnimCache = [];
    private readonly Dictionary<(int Slice, int Drifter, int AnimId), ArrayMesh[]> _drifterSliceAnimCache = [];
    private readonly Dictionary<(int Slice, int Slot, int Pal), Image?[]> _dynamicTileCache = [];
    private byte[]? _cachedStgAnmBytes;
    private readonly Dictionary<(int Drifter, int AnimSlot), ArrayMesh[]> _drifterOverworldAnimCache = [];
    private byte[]? _cachedOutAnmBytes;
    private readonly ArrayMesh[]?[] _stgObjFrames = new ArrayMesh[]?[15];

    /// <summary>
    /// Decodes and caches the high-poly PS2 3D skeletal model for playable Drifter <paramref name="drifterIndex"/>
    /// (0=Virginia, 1=Jet, 2=Clive, 3=Gallows) from <c>STG/STGMAP.BIN</c> slice 0, textured with their crisp
    /// 256×256 8bpp UV sheet from <c>SYS/SYS.BIN</c> blocks 7–10.
    /// </summary>
    private static readonly (int IdleStart, int IdleEnd, int WalkStart, int WalkEnd, int RunStart, int RunEnd, int ToolStart, int ToolEnd)[] DrifterStgAnimRanges =
    [
        (0x000800, 0x002710, 0x002710, 0x0052F0, 0x00A6D0, 0x00D440, 0x00D440, 0x00FB10), // Virginia (155b): idle, walk, run, tool/action
        (0x0772C0, 0x078DE0, 0x078DE0, 0x07B0E0, 0x07F2E0, 0x0817A0, 0x0817A0, 0x083B90), // Jet      (132b): idle, walk, run, tool/action
        (0x0CF120, 0x0D12B0, 0x0D12B0, 0x0D4090, 0x0D91F0, 0x0DC1B0, 0x0DC1B0, 0x0DEA50), // Clive    (153b): idle, walk, run, tool/action
        (0x140F20, 0x143080, 0x143080, 0x146630, 0x14C590, 0x14FA80, 0x14FA80, 0x1527E0), // Gallows  (162b): idle, walk, run, tool/action
    ];

    private byte[]? ReadStageAnimSlice(int start, int end)
    {
        if (end <= start) return null;
        string stgAnmPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3AnimationArchive.StageAnimFile);
        if (!File.Exists(stgAnmPath)) return null;
        using FileStream af = File.OpenRead(stgAnmPath);
        if (af.Length < end) return null;
        af.Seek(start, SeekOrigin.Begin);
        var buf = new byte[end - start];
        af.ReadExactly(buf, 0, buf.Length);
        return buf;
    }

    private StandardMaterial3D CreateDrifterSurfaceMaterial(Texture2D? texture) => new()
    {
        AlbedoTexture = texture,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert,
        SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Transparency = BaseMaterial3D.TransparencyEnum.Disabled,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
        Roughness = 1.0f,
        NextPass = GetRetailCelSketchPass(),
    };

    private Material? LoadDrifterArmsMaterial() =>
        _drifterArmsMat ??= (LoadDrifterArmsTexture() is { } tex ? CreateDrifterSurfaceMaterial(tex) : null);

    private Material? LoadDrifterHorseMaterial(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return null;
        return _drifterHorseMat[drifterIndex] ??= (LoadDrifterHorseTexture(drifterIndex) is { } tex ? CreateDrifterSurfaceMaterial(tex) : null);
    }

    private Material?[] LoadDrifterFootMaterials(int drifterIndex, Material? bodyMat)
    {
        Material? armsMat = LoadDrifterArmsMaterial();
        return armsMat is not null ? [bodyMat, armsMat] : [bodyMat];
    }

    private Material?[] LoadDrifterHorsebackMaterials(int drifterIndex, Material? bodyMat)
    {
        Material? horseMat = LoadDrifterHorseMaterial(drifterIndex) ?? bodyMat;
        Material? armsMat = LoadDrifterArmsMaterial() ?? bodyMat;
        return [horseMat, bodyMat, armsMat];
    }

    private static ArrayMesh BuildDrifterArrayMesh(Wild3MonsterMesh m, params Material?[] slotMaterials)
    {
        int maxSlot = 0;
        if (slotMaterials.Length > 1)
        {
            for (int i = 0; i < m.Vertices.Length; i++)
                if (m.Vertices[i].TextureSlot > maxSlot) maxSlot = m.Vertices[i].TextureSlot;
        }

        if (maxSlot == 0 || slotMaterials.Length <= 1)
        {
            var positions = new Vector3[m.Vertices.Length];
            var normals = new Vector3[m.Vertices.Length];
            var uvs = new Vector2[m.Vertices.Length];
            for (int i = 0; i < m.Vertices.Length; i++)
            {
                Wild3MonsterVertex v = m.Vertices[i];
                positions[i] = new Vector3(v.X, v.Y, v.Z);
                normals[i] = new Vector3(v.Nx, v.Ny, v.Nz);
                uvs[i] = new Vector2(v.U, v.V);
            }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = positions;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            // The console lights a model by its corners' normals and draws both sides alike, so a triangle's winding never
            // darkens it. Godot lights a triangle seen from behind with its normals reversed and takes counter-clockwise triangles as
            // their front: every triangle is wound counter-clockwise about its corners' normals, so each is lit by the disc's normals.
            int[] indices = (int[])m.Indices.Clone();
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                Vector3 a = positions[indices[t]], b = positions[indices[t + 1]], c = positions[indices[t + 2]];
                Vector3 corners = normals[indices[t]] + normals[indices[t + 1]] + normals[indices[t + 2]];
                if ((b - a).Cross(c - a).Dot(corners) < 0f) (indices[t + 1], indices[t + 2]) = (indices[t + 2], indices[t + 1]);
            }
            arrays[(int)Mesh.ArrayType.Index] = indices;
            var am = new ArrayMesh();
            am.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (slotMaterials.Length > 0 && slotMaterials[0] is { } mat0) am.SurfaceSetMaterial(0, mat0);
            return am;
        }

        int bucketCount = Math.Min(maxSlot + 1, slotMaterials.Length);
        var amMulti = new ArrayMesh();
        for (int slot = 0; slot < bucketCount; slot++)
        {
            var remap = new int[m.Vertices.Length];
            Array.Fill(remap, -1);
            var sPos = new List<Vector3>();
            var sNorm = new List<Vector3>();
            var sUv = new List<Vector2>();
            var sIdx = new List<int>();
            for (int t = 0; t + 2 < m.Indices.Length; t += 3)
            {
                int i0 = m.Indices[t], i1 = m.Indices[t + 1], i2 = m.Indices[t + 2];
                int triSlot = Math.Clamp(m.Vertices[i0].TextureSlot, 0, bucketCount - 1);
                if (triSlot != slot) continue;
                int AddVert(int vi)
                {
                    int mapped = remap[vi];
                    if (mapped >= 0) return mapped;
                    Wild3MonsterVertex v = m.Vertices[vi];
                    mapped = sPos.Count;
                    remap[vi] = mapped;
                    sPos.Add(new Vector3(v.X, v.Y, v.Z));
                    sNorm.Add(new Vector3(v.Nx, v.Ny, v.Nz));
                    sUv.Add(new Vector2(v.U, v.V));
                    return mapped;
                }
                int r0 = AddVert(i0), r1 = AddVert(i1), r2 = AddVert(i2);
                Vector3 a = sPos[r0], b = sPos[r1], c = sPos[r2];
                Vector3 corners = sNorm[r0] + sNorm[r1] + sNorm[r2];
                if ((b - a).Cross(c - a).Dot(corners) < 0f) (r1, r2) = (r2, r1);
                sIdx.Add(r0); sIdx.Add(r1); sIdx.Add(r2);
            }
            if (sIdx.Count == 0) continue;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = sPos.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = sNorm.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = sUv.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = sIdx.ToArray();
            int surfIdx = amMulti.GetSurfaceCount();
            amMulti.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (slotMaterials[slot] is { } sm) amMulti.SurfaceSetMaterial(surfIdx, sm);
        }
        return amMulti;
    }

    public ArrayMesh? LoadDrifterMesh(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return null;
        if (_drifterMeshes[drifterIndex] is { } cached) return cached;
        var range = DrifterStgAnimRanges[drifterIndex];
        byte[]? idleAnim = ReadStageAnimSlice(range.IdleStart, range.IdleEnd);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        Wild3MonsterMesh? m = null;
        if (idleAnim is not null && File.Exists(j00Path))
        {
            using FileStream jStream = File.OpenRead(j00Path);
            m = Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, idleAnim, 0f);
        }
        if (m is not { } mesh || mesh.Vertices.Length == 0 || mesh.Indices.Length == 0)
        {
            string mapPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3Map.File);
            if (!File.Exists(mapPath)) return null;
            using FileStream stream = File.OpenRead(mapPath);
            m = Wild3MonsterArchive.DecodeDrifterModel(stream, drifterIndex, drifterIndex == 0 ? idleAnim : null);
        }
        if (m is not { } resolved || resolved.Vertices.Length == 0 || resolved.Indices.Length == 0) return null;

        StandardMaterial3D mat = CreateDrifterSurfaceMaterial(LoadDrifterTexture(drifterIndex));
        ArrayMesh arrayMesh = BuildDrifterArrayMesh(resolved, LoadDrifterFootMaterials(drifterIndex, mat));
        _drifterMeshes[drifterIndex] = arrayMesh;
        return arrayMesh;
    }

    /// <summary>Decodes Virginia's retail train-cabin seated model from <c>STG/STGMAP.BIN</c> Slice 906 <c>sub[16][54..57]</c>.</summary>
    public ArrayMesh? LoadVirginiaSeatedMesh(Wild3Map? map = null)
    {
        if (_virginiaSeatedMesh is { } cached) return cached;
        ArrayMesh? idleMesh = LoadDrifterMesh(0);
        if (idleMesh is null) return null;
        if (map is not null && map.Slices.Count > 906)
        {
            string mapPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3Map.File);
            if (File.Exists(mapPath))
            {
                using FileStream fs = File.OpenRead(mapPath);
                if (Wild3MonsterArchive.DecodeSliceCharacterModel(fs, map.Slices[906].Offset, 54, 55, 56, 57, 0f, modelId: 0) is { Vertices.Length: > 0, Indices.Length: > 0 } m906)
                {
                    _virginiaSeatedMesh = BuildDrifterArrayMesh(m906, idleMesh.SurfaceGetMaterial(0));
                    return _virginiaSeatedMesh;
                }
            }
        }
        return idleMesh;
    }

    /// <summary>Decodes and caches a rigged stage NPC model from <c>STG/STGMAP.BIN</c> <c>sub[16]</c> with its retail texture sheet.</summary>
    private Material?[] BuildSliceNpcMaterials(Wild3Map map, int sliceIndex, int fallbackTextureIndex, IReadOnlyList<int>? textureSlots)
    {
        StandardMaterial3D MakeNpcMaterial(ImageTexture? tex) => new()
        {
            AlbedoTexture = tex,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = BaseMaterial3D.TransparencyEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Roughness = 1.0f,
            NextPass = GetRetailCelSketchPass(),
        };
        if (textureSlots is { Count: > 1 })
        {
            var mats = new Material?[textureSlots.Count];
            ImageTexture? fallback = LoadSliceTexture(map, sliceIndex, fallbackTextureIndex);
            for (int i = 0; i < textureSlots.Count; i++)
            {
                int texIdx = textureSlots[i] >= 0 ? textureSlots[i] : fallbackTextureIndex;
                mats[i] = MakeNpcMaterial(LoadSliceTexture(map, sliceIndex, texIdx) ?? fallback);
            }
            return mats;
        }
        return [MakeNpcMaterial(LoadSliceTexture(map, sliceIndex, fallbackTextureIndex))];
    }

    public ArrayMesh? LoadSliceNpcMesh(Wild3Map map, int sliceIndex, int drawSlot, int skelSlot, int meshSlot, int anmSlot, int textureIndex, float sampleFrame = 0f, IReadOnlyList<int>? textureSlots = null)
    {
        var key = (sliceIndex, drawSlot, skelSlot, meshSlot, anmSlot, textureIndex);
        if (_sliceNpcMeshes.TryGetValue(key, out ArrayMesh? cached)) return cached;
        if (sliceIndex < 0 || sliceIndex >= map.Slices.Count) return null;
        string mapPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3Map.File);
        if (!File.Exists(mapPath)) return null;
        using FileStream fs = File.OpenRead(mapPath);
        if (Wild3MonsterArchive.DecodeSliceCharacterModel(fs, map.Slices[sliceIndex].Offset, drawSlot, skelSlot, meshSlot, anmSlot, sampleFrame) is not { Vertices.Length: > 0, Indices.Length: > 0 } m)
            return null;
        Material?[] mats = BuildSliceNpcMaterials(map, sliceIndex, textureIndex, textureSlots);
        ArrayMesh am = BuildDrifterArrayMesh(m, mats);
        _sliceNpcMeshes[key] = am;
        return am;
    }

    /// <summary>Decodes and caches texture <paramref name="textureIndex"/> of a slice's texture sheets.</summary>
    public ImageTexture? LoadSliceTexture(Wild3Map map, int sliceIndex, int textureIndex)
    {
        if (_sliceTextures.TryGetValue((sliceIndex, textureIndex), out ImageTexture? cached)) return cached;
        if (sliceIndex < 0 || sliceIndex >= map.Slices.Count) return null;
        ImageTexture? tex = null;
        foreach (Wild3StageTexture st in map.DecodeStageTexturesByIndex(sliceIndex))
        {
            if (st.Index != textureIndex) continue;
            tex = ImageTexture.CreateFromImage(Image.CreateFromData(st.Width, st.Height, false, Image.Format.Rgba8, st.RgbaPixels));
            break;
        }
        _sliceTextures[(sliceIndex, textureIndex)] = tex;
        return tex;
    }

    /// <summary>Decodes an 8-frame retail animation cycle for a rigged stage NPC in <c>STG/STGMAP.BIN</c> <c>sub[16]</c>.</summary>
    private readonly Dictionary<Mesh, Transform3D[]> _meshJoints = new(ReferenceEqualityComparer.Instance);

    /// <summary>The joints a posed frame was drawn by, in the frame's own space, or null when it keeps none.</summary>
    public Transform3D[]? JointsOf(Mesh frame) => _meshJoints.TryGetValue(frame, out Transform3D[]? joints) ? joints : null;

    /// <summary>
    /// The console's joints in Godot's axes: the vertices are turned over Y and Z (x, -y, -z), so a joint's turn and
    /// place are turned over the same two axes.
    /// </summary>
    private static Transform3D[] GodotJoints(System.Numerics.Matrix4x4[] joints)
    {
        var result = new Transform3D[joints.Length];
        for (int i = 0; i < joints.Length; i++)
        {
            System.Numerics.Matrix4x4 m = joints[i];
            // a row-vector matrix sends the console's x axis to its first row; flipping y and z on both sides
            var x = new Vector3(m.M11, -m.M12, -m.M13);
            var y = -new Vector3(m.M21, -m.M22, -m.M23);
            var z = -new Vector3(m.M31, -m.M32, -m.M33);
            result[i] = new Transform3D(new Basis(x, y, z), new Vector3(m.M41, -m.M42, -m.M43));
        }
        return result;
    }

    public ArrayMesh[] LoadSliceNpcFrames(Wild3Map map, int sliceIndex, int drawSlot, int skelSlot, int meshSlot, int anmSlot, int textureIndex, IReadOnlyList<int>? textureSlots = null)
    {
        var key = (sliceIndex, drawSlot, skelSlot, meshSlot, anmSlot, textureIndex);
        if (_sliceNpcFrames.TryGetValue(key, out ArrayMesh[]? cached)) return cached;
        ArrayMesh? baseMesh = LoadSliceNpcMesh(map, sliceIndex, drawSlot, skelSlot, meshSlot, anmSlot, textureIndex, 0f, textureSlots);
        if (baseMesh is null) return [];
        Material?[] slotMats = BuildSliceNpcMaterials(map, sliceIndex, textureIndex, textureSlots);
        string mapPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3Map.File);
        if (!File.Exists(mapPath)) return [baseMesh];
        const int FrameCount = 8;
        var frames = new List<ArrayMesh>(FrameCount);
        using FileStream fs = File.OpenRead(mapPath);
        long sliceOff = map.Slices[sliceIndex].Offset;
        for (int f = 0; f < FrameCount; f++)
        {
            float sf = f * 6f;
            if (Wild3MonsterArchive.DecodeSliceCharacterModel(fs, sliceOff, drawSlot, skelSlot, meshSlot, anmSlot, sf) is { Vertices.Length: > 0, Indices.Length: > 0 } m)
            {
                ArrayMesh frame = BuildDrifterArrayMesh(m, slotMats);
                if (m.Joints is { } joints) _meshJoints[frame] = GodotJoints(joints);
                frames.Add(frame);
            }
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : [baseMesh];
        _sliceNpcFrames[key] = result;
        return result;
    }

    /// <summary>
    /// Decodes a smooth 12-frame retail walking cycle for Drifter <paramref name="drifterIndex"/> (0..3)
    /// from <c>SYS/J00.BIN</c> driven by that Drifter's 60-frame walk track in <c>STG/STGANM.BIN</c>.
    /// </summary>
    public ArrayMesh[] LoadDrifterWalkFrames(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        if (_drifterWalkFrames[drifterIndex] is { } cached) return cached;
        ArrayMesh? idleMesh = LoadDrifterMesh(drifterIndex);
        if (idleMesh is null) return [];
        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, idleMesh.SurfaceGetMaterial(0));
        var range = DrifterStgAnimRanges[drifterIndex];
        byte[]? walkAnim = ReadStageAnimSlice(range.WalkStart, range.WalkEnd);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (walkAnim is null || !File.Exists(j00Path)) return [idleMesh];

        const int FrameCount = 12;
        const float MaxFrame = 60f;
        var frames = new List<ArrayMesh>(FrameCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < FrameCount; f++)
        {
            float sampleFrame = 1f + (f * (MaxFrame - 1f) / FrameCount);
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, walkAnim, sampleFrame) is not { } m || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : [idleMesh];
        _drifterWalkFrames[drifterIndex] = result;
        return result;
    }

    /// <summary>
    /// Decodes a smooth 8-frame retail idle breathing cycle for Drifter <paramref name="drifterIndex"/> (0..3)
    /// from <c>SYS/J00.BIN</c> driven by that Drifter's 100-frame idle track in <c>STG/STGANM.BIN</c>.
    /// </summary>
    public ArrayMesh[] LoadDrifterIdleFrames(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        if (_drifterIdleFrames[drifterIndex] is { } cached) return cached;
        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null) return [];
        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        var range = DrifterStgAnimRanges[drifterIndex];
        byte[]? idleAnim = ReadStageAnimSlice(range.IdleStart, range.IdleEnd);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (idleAnim is null || !File.Exists(j00Path)) return [baseMesh];

        const int FrameCount = 8;
        const float MaxFrame = 100f;
        var frames = new List<ArrayMesh>(FrameCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < FrameCount; f++)
        {
            float sampleFrame = 1f + (f * (MaxFrame - 1f) / FrameCount);
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, idleAnim, sampleFrame) is not { } m || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : [baseMesh];
        _drifterIdleFrames[drifterIndex] = result;
        return result;
    }

    /// <summary>
    /// Decodes a smooth 12-frame retail sprint/run cycle for Drifter <paramref name="drifterIndex"/> (0..3)
    /// from <c>SYS/J00.BIN</c> driven by that Drifter's 30-frame dash/run track in <c>STG/STGANM.BIN</c>.
    /// </summary>
    public ArrayMesh[] LoadDrifterRunFrames(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        if (_drifterRunFrames[drifterIndex] is { } cached) return cached;
        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null) return [];
        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        var range = DrifterStgAnimRanges[drifterIndex];
        byte[]? runAnim = ReadStageAnimSlice(range.RunStart, range.RunEnd);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (runAnim is null || !File.Exists(j00Path)) return LoadDrifterWalkFrames(drifterIndex);

        const int FrameCount = 12;
        const float MaxFrame = 30f;
        var frames = new List<ArrayMesh>(FrameCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < FrameCount; f++)
        {
            float sampleFrame = 1f + (f * (MaxFrame - 1f) / FrameCount);
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, runAnim, sampleFrame) is not { } m || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : LoadDrifterWalkFrames(drifterIndex);
        _drifterRunFrames[drifterIndex] = result;
        return result;
    }

    /// <summary>
    /// Decodes a smooth 8-frame retail battle animation clip for Drifter <paramref name="drifterIndex"/> (0..3)
    /// from <c>SYS/J00.BIN</c> driven by <c>BTL/BTLANM.BIN</c> (Idle, Shoot, Gatling, Reload, Arcana, Guard, Item, Hurt, Ko, Victory).
    /// </summary>
    public ArrayMesh[] LoadDrifterBattleClipFrames(int drifterIndex, Wild3DrifterBattleClip clip)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        int ci = Math.Clamp((int)clip, 0, 17);
        if (_drifterBattleClips[drifterIndex, ci] is { } cached) return cached;
        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null) return [];
        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        string btlAnmPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "BTL", "BTLANM.BIN");
        if (!File.Exists(j00Path) || !File.Exists(btlAnmPath)) return LoadDrifterIdleFrames(drifterIndex);

        using FileStream jStream = File.OpenRead(j00Path);
        using FileStream aStream = File.OpenRead(btlAnmPath);
        Wild3MonsterMesh[] decoded = Wild3MonsterArchive.DecodeDrifterBattleClip(jStream, aStream, drifterIndex, clip, sampleCount: 8);
        if (decoded.Length == 0) return LoadDrifterIdleFrames(drifterIndex);
        var result = new ArrayMesh[decoded.Length];
        for (int i = 0; i < decoded.Length; i++)
            result[i] = BuildDrifterArrayMesh(decoded[i], footMats);
        _drifterBattleClips[drifterIndex, ci] = result;
        return result;
    }

    /// <summary>
    /// Decodes and caches a smooth 8-frame integrated 189–219-bone Horseback battle animation clip for Drifter
    /// <paramref name="drifterIndex"/> (0..3) from <c>BTL/BTLANM.BIN</c> Slice 2 (<c>SCUS_972.03 0x002E8EE8</c>,
    /// sector 992, mapped via <c>0x004DB010</c>) textured across 3 surfaces: Steed, Body, and ARM weapons.
    /// </summary>
    public ArrayMesh[] LoadDrifterHorsebackBattleClipFrames(int drifterIndex, Wild3DrifterBattleClip clip, bool stationary = false)
    {
        if (drifterIndex < 0 || drifterIndex > 3 || Executable is not { } exe) return [];
        int hbClip = Wild3MonsterArchive.MapFootToHorsebackBattleClip(clip, stationary);
        if (_drifterHorsebackClips[drifterIndex, hbClip] is { } cached) return cached;
        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null) return [];
        string btlAnmPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleEffectArchive.BattleEffectFile);
        if (!File.Exists(btlAnmPath)) return LoadDrifterBattleClipFrames(drifterIndex, clip);

        using FileStream aStream = File.OpenRead(btlAnmPath);
        Wild3MonsterMesh[] decoded = Wild3MonsterArchive.DecodeDrifterHorsebackBattleClip(exe, aStream, drifterIndex, hbClip, sampleCount: 8);
        if (decoded.Length == 0) return LoadDrifterBattleClipFrames(drifterIndex, clip);
        Material?[] hbMats = LoadDrifterHorsebackMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        var result = new ArrayMesh[decoded.Length];
        for (int i = 0; i < decoded.Length; i++)
            result[i] = BuildDrifterArrayMesh(decoded[i], hbMats);
        _drifterHorsebackClips[drifterIndex, hbClip] = result;
        return result;
    }

    public ArrayMesh? LoadMonsterMesh(int monsterId)
    {
        if (Monsters is not { } monsters || !File.Exists(MonsterPath)) return null;
        using FileStream stream = File.OpenRead(MonsterPath);
        if (monsters.DecodeMesh(stream, monsterId) is not { } m || m.Vertices.Length == 0 || m.Indices.Length == 0)
            return null;

        var positions = new Vector3[m.Vertices.Length];
        var normals = new Vector3[m.Vertices.Length];
        var uvs = new Vector2[m.Vertices.Length];
        for (int i = 0; i < m.Vertices.Length; i++)
        {
            Wild3MonsterVertex v = m.Vertices[i];
            positions[i] = new Vector3(v.X, v.Y, v.Z);
            normals[i] = new Vector3(v.Nx, v.Ny, v.Nz);
            uvs[i] = new Vector2(v.U, v.V);
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = m.Indices;

        var arrayMesh = new ArrayMesh();
        arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        ImageTexture? monTex = LoadMonsterTexture(monsterId);
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = monTex,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = 0.25f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Roughness = 0.85f,
            NextPass = GetRetailCelSketchPass(monTex),
        };
        arrayMesh.SurfaceSetMaterial(0, mat);
        return arrayMesh;
    }

    private StandardMaterial3D CreateMonsterSurfaceMaterial(ImageTexture? monTex) => new()
    {
        AlbedoTexture = monTex,
        DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
        AlphaScissorThreshold = 0.25f,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
        Roughness = 0.85f,
        NextPass = GetRetailCelSketchPass(monTex),
    };

    /// <summary>
    /// Decodes a smooth 8-frame retail skeletal animation cycle for any monster or boss in <c>BTL/BTLMON.BIN</c>,
    /// sharing one cel-shaded <see cref="StandardMaterial3D"/> across all frames.
    /// </summary>
    /// <summary>Shared radial ground-shadow material reused by field avatars and <c>BTL/BTLMON.BIN +0xF0</c> battle combatants.</summary>
    public StandardMaterial3D GetSoftShadowMaterial()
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

    public ArrayMesh[] LoadMonsterIdleFrames(int monsterId) => LoadMonsterClipFrames(monsterId, Wild3MonsterAnimClip.Idle);

    /// <summary>
    /// Decodes a smooth 8-frame retail skeletal animation cycle for any monster or boss in <c>BTL/BTLMON.BIN</c>
    /// for the requested <paramref name="clip"/> (Idle, Hurt, Death, Attack), sharing one cel-shaded material.
    /// </summary>
    public ArrayMesh[] LoadMonsterClipFrames(int monsterId, Wild3MonsterAnimClip clip) =>
        LoadMonsterAnimIdFrames(monsterId, (int)clip / 2);

    /// <summary>
    /// Decodes an 8-frame skeletal animation cycle for <paramref name="monsterId"/> at exact retail
    /// <c>BTL/BTLMON.BIN</c> animation track <paramref name="animId"/> (<c>sub[15 + animId * 2]</c>:
    /// <c>0=Idle</c>, <c>1=Move</c>, <c>9=Hurt</c>, <c>10=Death</c>, <c>11..17=ActionSlot +0x1C</c>, <c>+0x138=BossDeath</c>),
    /// sharing one cel-shaded material and unified cache across all clips.
    /// </summary>
    public ArrayMesh[] LoadMonsterAnimIdFrames(int monsterId, int animId)
    {
        if (monsterId < 0 || animId < 0) return [];
        var key = (monsterId, animId);
        if (_monsterAnimIdFrames.TryGetValue(key, out ArrayMesh[]? cached)) return cached;
        if (Monsters is not { } monsters || !File.Exists(MonsterPath)) return [];
        using FileStream stream = File.OpenRead(MonsterPath);
        Wild3MonsterMesh[] decoded = monsters.DecodeMeshAnimation(stream, monsterId, clipIndex: animId * 2, sampleCount: 8);
        if (decoded.Length == 0) return [];
        Material? sharedMat = (_monsterAnimIdFrames.TryGetValue((monsterId, 0), out ArrayMesh[]? idleArr) && idleArr is { Length: > 0 })
            ? idleArr[0].SurfaceGetMaterial(0)
            : CreateMonsterSurfaceMaterial(LoadMonsterTexture(monsterId));
        var result = new ArrayMesh[decoded.Length];
        for (int i = 0; i < decoded.Length; i++)
            result[i] = BuildDrifterArrayMesh(decoded[i], sharedMat);
        _monsterAnimIdFrames[key] = result;
        return result;
    }

    private readonly Dictionary<int, ArrayMesh[]> _battleOdtVfxFrames = [];
    private readonly Dictionary<(int OdtIndex, int TextureIndex), ImageTexture?> _battleOdtVfxTextures = [];

    /// <summary>
    /// Resolves a retail battle action ID (<c>0..1023</c> in <c>SCUS_972.03 0x00468950</c>) to its
    /// <c>BTL/BTLODT.BIN</c> effect archive index (<c>0..191</c>), or <c>-1</c> if none.
    /// </summary>
    public int ResolveActionBattleEffectOdtIndex(int actionId) =>
        Executable is { } exe && actionId >= 0 && actionId < exe.Actions.Count
            ? exe.Actions[actionId].BattleEffectOdtIndex
            : -1;

    /// <summary>
    /// Decodes 8bpp CSM1-unswizzled texture <paramref name="textureIndex"/> from <c>BTL/BTLODT.BIN</c> entry
    /// <paramref name="odtEntryIndex"/> (<c>0..191</c>, indexed by <c>SCUS_972.03 0x002E95F0</c>).
    /// </summary>
    public ImageTexture? LoadBattleObjectEntryTexture(int odtEntryIndex, int textureIndex = 0)
    {
        if (odtEntryIndex < 0 || odtEntryIndex >= Wild3Executable.BattleObjectCount || textureIndex < 0) return null;
        var key = (odtEntryIndex, textureIndex);
        if (_battleOdtVfxTextures.TryGetValue(key, out ImageTexture? cached)) return cached;
        ImageTexture? tex = null;
        if (Executable is { } exe)
        {
            string odtPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.BattleObjectFile);
            if (File.Exists(odtPath))
            {
                using FileStream stream = File.OpenRead(odtPath);
                if (Wild3BattleArenaArchive.DecodeBattleObjectEntryTexture(exe, stream, stream.Length, odtEntryIndex, textureIndex) is { } dec)
                    tex = ImageTexture.CreateFromImage(Image.CreateFromData(dec.Width, dec.Height, false, Image.Format.Rgba8, dec.RgbaPixels));
            }
        }
        _battleOdtVfxTextures[key] = tex;
        return tex;
    }

    /// <summary>
    /// Decodes a smooth retail 3D <c>216</c>/<c>213</c> battle effect or Guardian Summon animation for
    /// <c>BTL/BTLODT.BIN</c> entry <paramref name="odtEntryIndex"/> (<c>0..191</c>), textured with that entry's own
    /// primary 8bpp CSM1 sheet (512×512 for Guardians, 256×256 for Arcana/Missile/Gunblaze/boss effects).
    /// </summary>
    public ArrayMesh[] LoadBattleObjectVfxFrames(int odtEntryIndex, int sampleCount = 8)
    {
        if (odtEntryIndex < 0 || odtEntryIndex >= Wild3Executable.BattleObjectCount) return [];
        if (_battleOdtVfxFrames.TryGetValue(odtEntryIndex, out ArrayMesh[]? cached)) return cached;
        if (Executable is not { } exe) return [];
        string odtPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.BattleObjectFile);
        if (!File.Exists(odtPath)) return [];
        byte[]? entryBytes;
        using (FileStream stream = File.OpenRead(odtPath))
            entryBytes = Wild3BattleArenaArchive.ReadBattleObjectEntry(exe, stream, stream.Length, odtEntryIndex);
        if (entryBytes is null)
        {
            _battleOdtVfxFrames[odtEntryIndex] = [];
            return [];
        }
        Wild3MonsterMesh[] decoded = Wild3MonsterArchive.DecodeBattleObjectAnimation(entryBytes, odtEntryIndex, sampleCount);
        if (decoded.Length == 0)
        {
            _battleOdtVfxFrames[odtEntryIndex] = [];
            return [];
        }
        ImageTexture? entryTex = null;
        var texKey = (odtEntryIndex, 0);
        if (!_battleOdtVfxTextures.TryGetValue(texKey, out entryTex))
        {
            if (Wild3BattleArenaArchive.DecodeBattleObjectEntryTexture(entryBytes, 0) is { } dec)
                entryTex = ImageTexture.CreateFromImage(Image.CreateFromData(dec.Width, dec.Height, false, Image.Format.Rgba8, dec.RgbaPixels));
            _battleOdtVfxTextures[texKey] = entryTex;
        }
        bool isGuardian = odtEntryIndex is >= 60 and <= 71;
        ImageTexture? resolvedTex = entryTex ?? LoadBattleObjectTexture(0);
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = resolvedTex,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = isGuardian ? BaseMaterial3D.TransparencyEnum.AlphaScissor : BaseMaterial3D.TransparencyEnum.Alpha,
            AlphaScissorThreshold = 0.25f,
            ShadingMode = isGuardian ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded,
            BlendMode = isGuardian ? BaseMaterial3D.BlendModeEnum.Mix : BaseMaterial3D.BlendModeEnum.Add,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Roughness = 0.78f,
            NextPass = isGuardian ? GetRetailCelSketchPass(resolvedTex) : null,
        };
        var result = new ArrayMesh[decoded.Length];
        for (int i = 0; i < decoded.Length; i++)
            result[i] = BuildDrifterArrayMesh(decoded[i], mat);
        _battleOdtVfxFrames[odtEntryIndex] = result;
        return result;
    }

    /// <summary>
    /// Decodes a smooth 8-frame retail 3D skeletal summon animation for Guardian Medium <paramref name="guardianIndex"/>
    /// (<c>0..11</c>) from its exact <c>BTL/BTLODT.BIN</c> entry (<c>60..71</c>) via
    /// <see cref="Wild3Executable.GuardianSummonOdtIndex"/>, textured with its own 512×512 8bpp CSM1 sheet.
    /// </summary>
    public ArrayMesh[] LoadGuardianSummonFrames(int guardianIndex)
    {
        int gi = ((guardianIndex % 12) + 12) % 12;
        if (_guardianSummonFrames[gi] is { } cached) return cached;
        if (Executable is not { } exe) return [];
        int odtIndex = exe.GuardianSummonOdtIndex(gi);
        ArrayMesh[] result = odtIndex >= 0 ? LoadBattleObjectVfxFrames(odtIndex, sampleCount: 8) : [];
        _guardianSummonFrames[gi] = result;
        return result;
    }

    /// <summary>
    /// Decodes an 8-frame retail field Tool / Action animation for Drifter <paramref name="drifterIndex"/> (0..3)
    /// from <c>SYS/J00.BIN</c> driven by <c>STG/STGANM.BIN</c>.
    /// </summary>
    public ArrayMesh[] LoadDrifterToolFrames(int drifterIndex)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        if (_drifterToolFrames[drifterIndex] is { } cached) return cached;
        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null) return [];
        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        var range = DrifterStgAnimRanges[drifterIndex];
        byte[]? toolAnim = ReadStageAnimSlice(range.ToolStart, range.ToolEnd);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (toolAnim is null || !File.Exists(j00Path)) return LoadDrifterIdleFrames(drifterIndex);

        const int FrameCount = 8;
        const float MaxFrame = 21f;
        var frames = new List<ArrayMesh>(FrameCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < FrameCount; f++)
        {
            float sampleFrame = 1f + (f * (MaxFrame - 1f) / FrameCount);
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, toolAnim, sampleFrame) is not { } m || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : LoadDrifterIdleFrames(drifterIndex);
        _drifterToolFrames[drifterIndex] = result;
        return result;
    }

    /// <summary>
    /// Decodes any retail field/cutscene Drifter animation from <c>SYS/J00.BIN</c>: common slots <c>0..46</c> from
    /// <c>STG/STGANM.BIN</c> (178 tracks) and slice-local story cutscene slots <c>56+</c> from
    /// <c>STG/STGMAP.BIN</c> block 17 (<c>SCUS_972.03 0x00161394..0x0016145C</c>, 7,125 tracks across 201 slices).
    /// </summary>
    public ArrayMesh[] LoadDrifterStageAnimFrames(int drifterIndex, int animId, Wild3Map? map = null, int sliceIndex = -1)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        int slot = animId & 0xFF;
        if (slot == 0) return LoadDrifterIdleFrames(drifterIndex);
        if (slot == 1) return LoadDrifterWalkFrames(drifterIndex);
        if (slot == 4) return LoadDrifterRunFrames(drifterIndex);
        if (slot == 5) return LoadDrifterToolFrames(drifterIndex);
        if (slot >= Wild3Map.SliceCutsceneAnimBaseSlot && map is not null && sliceIndex >= 0 && sliceIndex < map.Slices.Count)
            return LoadDrifterSliceAnimFrames(map, sliceIndex, drifterIndex, slot);
        if (slot < 0 || slot >= Wild3AnimationArchive.DrifterTrackStride) return LoadDrifterIdleFrames(drifterIndex);
        if (_drifterStageAnimCache.TryGetValue((drifterIndex, slot), out ArrayMesh[]? cached)) return cached;

        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null || StageAnimations is not { } anims) return [];
        string animPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3AnimationArchive.StageAnimFile);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (!File.Exists(animPath) || !File.Exists(j00Path)) return LoadDrifterIdleFrames(drifterIndex);
        _cachedStgAnmBytes ??= File.ReadAllBytes(animPath);

        int pairIdx = drifterIndex * Wild3AnimationArchive.DrifterTrackStride + slot;
        if (!anims.TryReadPackedTrack(_cachedStgAnmBytes, pairIdx, out byte[] packedAnim, out int totalFrames))
        {
            ArrayMesh[] fallback = LoadDrifterIdleFrames(drifterIndex);
            _drifterStageAnimCache[(drifterIndex, slot)] = fallback;
            return fallback;
        }

        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        int sampleCount = totalFrames <= 2 ? 1 : Math.Clamp(totalFrames / 6, 4, 10);
        var frames = new List<ArrayMesh>(sampleCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < sampleCount; f++)
        {
            float sampleFrame = sampleCount > 1 ? 1f + (f * (totalFrames - 1f) / sampleCount) : 0f;
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, packedAnim, sampleFrame) is not { } m
                || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : LoadDrifterIdleFrames(drifterIndex);
        if (_drifterStageAnimCache.Count >= 96) _drifterStageAnimCache.Clear();
        _drifterStageAnimCache[(drifterIndex, slot)] = result;
        return result;
    }

    /// <summary>
    /// Decodes a slice-local Drifter story-cutscene animation (<c>animId &gt;= 56</c>) from <c>STG/STGMAP.BIN</c>
    /// block 17 (<c>SCUS_972.03 0x00161394..0x0016145C</c>) skinned onto <c>SYS/J00.BIN</c>.
    /// </summary>
    /// <summary>
    /// Decodes a 256x256 RGBA facial/dynamic texture sheet from <c>STG/STGMAP.BIN</c> block 19 (<c>0x001C448C</c>)
    /// paired with the slice's block 21 CSM1 palette.
    /// </summary>
    public ImageTexture? LoadSliceDynamicTextureSheet(Wild3Map map, int sliceIndex, int slotIndex, int paletteIndex = 0)
    {
        if (sliceIndex < 0 || sliceIndex >= map.Slices.Count) return null;
        Wild3StageTexture? sheet = map.DecodeDynamicTextureSheet(map.Slices[sliceIndex], slotIndex, paletteIndex);
        if (sheet is not { } tex) return null;
        return ImageTexture.CreateFromImage(Image.CreateFromData(tex.Width, tex.Height, false, Image.Format.Rgba8, tex.RgbaPixels));
    }

    /// <summary>
    /// Decodes and caches all 16 linear 64x64 RGBA facial/dynamic tiles (<c>0x001E06E0</c>) from <c>STG/STGMAP.BIN</c>
    /// block 19 slot <paramref name="slotIndex"/> using the slice's block 21 CSM1 palette.
    /// </summary>
    public Image?[] LoadSliceDynamicTextureTiles(Wild3Map map, int sliceIndex, int slotIndex, int paletteIndex = 0)
    {
        if (sliceIndex < 0 || sliceIndex >= map.Slices.Count || slotIndex < 0 || slotIndex >= 16) return [];
        var key = (sliceIndex, slotIndex, paletteIndex);
        if (_dynamicTileCache.TryGetValue(key, out Image?[]? cached)) return cached;
        var tiles = new Image?[16];
        Wild3MapSlice slice = map.Slices[sliceIndex];
        for (int t = 0; t < 16; t++)
        {
            if (map.DecodeDynamicTextureTile(slice, slotIndex, t, paletteIndex) is { Length: 64 * 64 * 4 } rgba)
                tiles[t] = Image.CreateFromData(64, 64, false, Image.Format.Rgba8, rgba);
        }
        if (_dynamicTileCache.Count >= 64) _dynamicTileCache.Clear();
        _dynamicTileCache[key] = tiles;
        return tiles;
    }

    public ArrayMesh[] LoadDrifterSliceAnimFrames(Wild3Map map, int sliceIndex, int drifterIndex, int animId)
    {
        if (drifterIndex < 0 || drifterIndex > 3 || sliceIndex < 0 || sliceIndex >= map.Slices.Count) return [];
        int slot = animId & 0xFF;
        if (slot < Wild3Map.SliceCutsceneAnimBaseSlot) return LoadDrifterStageAnimFrames(drifterIndex, slot);
        if (_drifterSliceAnimCache.TryGetValue((sliceIndex, drifterIndex, slot), out ArrayMesh[]? cached)) return cached;
        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (baseMesh is null || !File.Exists(j00Path)
            || !map.TryReadSliceDrifterAnim(map.Slices[sliceIndex], drifterIndex, slot, out byte[] packedAnim, out int totalFrames))
        {
            ArrayMesh[] fallback = LoadDrifterIdleFrames(drifterIndex);
            _drifterSliceAnimCache[(sliceIndex, drifterIndex, slot)] = fallback;
            return fallback;
        }
        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        int sampleCount = totalFrames <= 2 ? 1 : Math.Clamp(totalFrames / 6, 4, 10);
        var frames = new List<ArrayMesh>(sampleCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < sampleCount; f++)
        {
            float sampleFrame = sampleCount > 1 ? 1f + (f * (totalFrames - 1f) / sampleCount) : 0f;
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, packedAnim, sampleFrame) is not { } m
                || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : LoadDrifterIdleFrames(drifterIndex);
        if (_drifterSliceAnimCache.Count >= 96) _drifterSliceAnimCache.Clear();
        _drifterSliceAnimCache[(sliceIndex, drifterIndex, slot)] = result;
        return result;
    }

    /// <summary>
    /// Decodes any of the 32 retail Planet Filgaia Overworld Drifter animations (<c>animSlot</c> in <c>0..7</c>,
    /// 8-slot stride per Drifter: 0=Idle, 1=Walk, 2=Slow, 3=Action, 4=Run, 5=Tool/Radar, 6..7=Mount) from
    /// <c>SYS/J00.BIN</c> driven by <c>STG/OUTANM.BIN</c>.
    /// </summary>
    public ArrayMesh[] LoadDrifterOverworldAnimFrames(int drifterIndex, int animSlot)
    {
        if (drifterIndex < 0 || drifterIndex > 3) return [];
        int slot = Math.Clamp(animSlot, 0, Wild3AnimationArchive.OverworldTrackStride - 1);
        if (_drifterOverworldAnimCache.TryGetValue((drifterIndex, slot), out ArrayMesh[]? cached)) return cached;

        ArrayMesh? baseMesh = LoadDrifterMesh(drifterIndex);
        if (baseMesh is null || OverworldAnimations is not { } anims) return LoadDrifterIdleFrames(drifterIndex);
        string animPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3AnimationArchive.OverworldAnimFile);
        string j00Path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "SYS", "J00.BIN");
        if (!File.Exists(animPath) || !File.Exists(j00Path)) return LoadDrifterIdleFrames(drifterIndex);
        _cachedOutAnmBytes ??= File.ReadAllBytes(animPath);

        int pairIdx = drifterIndex * Wild3AnimationArchive.OverworldTrackStride + slot;
        if (!anims.TryReadPackedTrack(_cachedOutAnmBytes, pairIdx, out byte[] packedAnim, out int totalFrames))
            return LoadDrifterIdleFrames(drifterIndex);

        Material?[] footMats = LoadDrifterFootMaterials(drifterIndex, baseMesh.SurfaceGetMaterial(0));
        int sampleCount = totalFrames <= 2 ? 1 : Math.Clamp(totalFrames / 6, 4, 10);
        var frames = new List<ArrayMesh>(sampleCount);
        using FileStream jStream = File.OpenRead(j00Path);
        for (int f = 0; f < sampleCount; f++)
        {
            float sampleFrame = sampleCount > 1 ? 1f + (f * (totalFrames - 1f) / sampleCount) : 0f;
            if (Wild3MonsterArchive.DecodeJ00DrifterModel(jStream, drifterIndex, packedAnim, sampleFrame) is not { } m
                || m.Vertices.Length == 0 || m.Indices.Length == 0)
                continue;
            frames.Add(BuildDrifterArrayMesh(m, footMats));
        }
        ArrayMesh[] result = frames.Count > 0 ? frames.ToArray() : LoadDrifterIdleFrames(drifterIndex);
        _drifterOverworldAnimCache[(drifterIndex, slot)] = result;
        return result;
    }

    /// <summary>
    /// Decodes an 8-frame retail skeletal animation for one of the 15 rigged objects in <c>STG/STGOBJ.BIN</c>
    /// (entries 7..11 hold the 18–23 bone rigged mounts and field objects).
    /// </summary>
    public ArrayMesh[] LoadStgObjFrames(int objectIndex)
    {
        if (objectIndex < 0 || objectIndex >= 15) return [];
        if (_stgObjFrames[objectIndex] is { } cached) return cached;
        string objPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, "STG", "STGOBJ.BIN");
        if (!File.Exists(objPath)) return [];
        _cachedStgObjBytes ??= File.ReadAllBytes(objPath);
        Wild3MonsterMesh[] decoded = Wild3MonsterArchive.DecodeStgObjAnimation(_cachedStgObjBytes, objectIndex, sampleCount: 8);
        if (decoded.Length == 0) return [];
        // STG/STGOBJ.BIN holds two 256x256 8bpp shared field-object sheets (sheet 0: horses/dolls/props, sheet 1: tools/effects).
        int sheetIdx = objectIndex is >= 7 and <= 12 ? 0 : 1;
        int palIdx = objectIndex is >= 7 and <= 9 ? 13 : (objectIndex is 11 or 12 ? 14 : 15);
        ImageTexture? stgTex = LoadStageObjectTexture(sheetIdx, palIdx);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = stgTex is not null ? Colors.White : new Color(0.68f, 0.52f, 0.34f),
            AlbedoTexture = stgTex,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.82f,
            NextPass = GetRetailCelSketchPass(),
        };
        var result = new ArrayMesh[decoded.Length];
        for (int i = 0; i < decoded.Length; i++)
            result[i] = BuildDrifterArrayMesh(decoded[i], mat);
        _stgObjFrames[objectIndex] = result;
        return result;
    }

    /// <summary>Maps each retail Wild Arms 3 Field Tool to its shared 3D mesh entry (<c>0..14</c>) in <c>STG/STGOBJ.BIN</c>.</summary>
    public static int FieldToolStgObjIndex(Wild3Tool tool) => tool switch
    {
        Wild3Tool.Tindercrest => 0,
        Wild3Tool.GaleCrest => 1,
        Wild3Tool.ChangeCrest => 2,
        Wild3Tool.Boomerang => 3,
        Wild3Tool.Bombs => 4,
        Wild3Tool.Freezer => 5,
        Wild3Tool.Lighter => 6,
        Wild3Tool.Accelerator => 10,
        Wild3Tool.Detector => 10,
        Wild3Tool.SteadyDoll => 11,
        Wild3Tool.KramerDolls => 12,
        Wild3Tool.MightyGloves => 13,
        _ => 14, // Radar search ring
    };

    /// <summary>Decodes the retail <c>STG/STGOBJ.BIN</c> 3D mesh frames for Field Tool <paramref name="tool"/>.</summary>
    public ArrayMesh[] LoadFieldToolFrames(Wild3Tool tool) => LoadStgObjFrames(FieldToolStgObjIndex(tool));

    private byte[]? _cachedExeBytes;

    private byte[]? LoadExecutableBytes()
    {
        if (_cachedExeBytes is not null) return _cachedExeBytes;
        string exePath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3Executable.File);
        if (!File.Exists(exePath)) return null;
        _cachedExeBytes = File.ReadAllBytes(exePath);
        return _cachedExeBytes;
    }

    public Wild3SfxBank? LoadBattleSfxBank(int bankIndex)
    {
        string path = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3SfxBank.BattleSfxFile);
        if (LoadExecutableBytes() is not { } exeBytes || !File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        return Wild3SfxBank.ReadArchiveBank(exeBytes, Wild3SfxBank.BattleSfxTableAddress, Wild3SfxBank.BattleSfxBankCount, stream, stream.Length, bankIndex);
    }

    private readonly Dictionary<(Wild3SfxBank Bank, int Track), AudioStreamWav?> _sfxTrackCache = [];

    public Wild3SfxBank? LoadStageSfxBank(int bankIndex)
    {
        string stgSePath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3SfxBank.StageSfxFile);
        if (LoadExecutableBytes() is not { } exe || !File.Exists(stgSePath)) return null;
        using FileStream s = File.OpenRead(stgSePath);
        int idx = Math.Clamp(bankIndex, 0, Wild3SfxBank.StageSfxBankCount - 1);
        return Wild3SfxBank.ReadArchiveBank(exe, Wild3SfxBank.StageSfxTableAddress, Wild3SfxBank.StageSfxBankCount, s, s.Length, idx);
    }

    /// <summary>
    /// Loads a stage's primary (<paramref name="slot"/> 0: <c>Header[5]</c> + <c>Header[7]</c> <c>SShd</c>, Slot 2
    /// <c>0x2000</c>) or secondary (<paramref name="slot"/> 1: <c>Header[6]</c> + <c>Header[8]</c> <c>SShd</c>,
    /// Slot 3 <c>0x1000</c>) sound bank from <c>STG/STGSE.BIN</c> (<c>SCUS_972.03 0x0016466C..0x001646BC</c>).
    /// </summary>
    public Wild3SfxBank? LoadStageSfxBank(Wild3EventImage eventImage, int slot)
    {
        int bankIndex = slot == 0 ? eventImage.FirstStage : slot == 1 ? eventImage.SecondStage : -1;
        if (bankIndex < 0 || bankIndex >= Wild3SfxBank.StageSfxBankCount) return null;
        string stgSePath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3SfxBank.StageSfxFile);
        if (LoadExecutableBytes() is not { } exe || !File.Exists(stgSePath)) return null;
        using FileStream s = File.OpenRead(stgSePath);
        ReadOnlySpan<byte> sshd = eventImage.GetStageSfxHeader(slot);
        return Wild3SfxBank.ReadArchiveBankWithHeader(
            exe, Wild3SfxBank.StageSfxTableAddress, Wild3SfxBank.StageSfxBankCount, s, s.Length, bankIndex, sshd);
    }

    private AudioStreamWav? DecodeSfxTrack(Wild3SfxBank? bank, int trackIndex)
    {
        if (bank is null) return null;
        var key = (bank, trackIndex);
        if (_sfxTrackCache.TryGetValue(key, out AudioStreamWav? cached)) return cached;
        byte[] pcm = bank.HasSshd ? bank.DecodeTrackPcm16(trackIndex) : bank.DecodeClipPcm16(trackIndex);
        AudioStreamWav? wav = pcm.Length == 0
            ? null
            : new AudioStreamWav { Data = pcm, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Wild3SfxBank.DefaultSampleRate, Stereo = false };
        _sfxTrackCache[key] = wav;
        return wav;
    }

    /// <summary>
    /// Resolves and synthesizes any retail PS2 SFX ID (<c>SCUS_972.03 0x001A0940</c>): remaps <c>0x0001xxxx</c>
    /// through <paramref name="stageImage"/>'s <c>Header[4]</c> table onto Slot 2 (<c>| 0x2000</c>), then dispatches
    /// across Slot 0 (<c>0x8000</c> SYS), Slot 1 (<c>0x4000</c> Field Shared / Battle Core), Slot 2 (<c>0x2000</c>
    /// Stage Primary / Battle Magic), and Slot 3 (<c>0x1000</c> Stage Secondary).
    /// </summary>
    public AudioStreamWav? ResolveRetailSfxClip(
        int sfxId,
        Wild3EventImage? stageImage = null,
        Wild3SfxBank? stagePrimaryBank = null,
        Wild3SfxBank? stageSecondaryBank = null,
        bool inBattle = false)
    {
        int resolved = stageImage is not null ? stageImage.ResolveStageSfxId(sfxId) : sfxId;
        if (resolved < 0) return null;
        int track = resolved & 0xFF;

        if ((resolved & 0x8000) != 0)
            return DecodeSfxTrack(SfxBank, track);
        if ((resolved & 0x4000) != 0)
            return DecodeSfxTrack(inBattle ? BattleSfxBank : FieldSharedSfxBank, track);
        if ((resolved & 0x2000) != 0)
            return inBattle
                ? DecodeSfxTrack(BattleMagicSfxBank, track)
                : DecodeSfxTrack(stagePrimaryBank, track) ?? DecodeSfxTrack(stageSecondaryBank, track) ?? DecodeSfxTrack(FieldSharedSfxBank, track);
        if ((resolved & 0x1000) != 0)
            return DecodeSfxTrack(stageSecondaryBank, track) ?? DecodeSfxTrack(stagePrimaryBank, track);

        // Plain low track index (0..125): route to active battle core or system UI bank.
        Wild3SfxBank? defaultBank = inBattle ? BattleSfxBank : SfxBank;
        return DecodeSfxTrack(defaultBank, track);
    }

    private readonly Dictionary<(int MonsterId, int Slot, int Track), AudioStreamWav?> _monsterSfxCache = [];
    private readonly Dictionary<(int ActionId, int Track), AudioStreamWav?> _actionSfxCache = [];

    /// <summary>Decodes one battle sound effect track from <c>BTL/BTLSE.BIN</c> core (<c>0x4000</c>) or magic (<c>0x2000</c>) bank.</summary>
    public AudioStreamWav? LoadBattleSfxClip(int sfxOrTrackId) =>
        ResolveRetailSfxClip(sfxOrTrackId, inBattle: true);

    /// <summary>
    /// Decodes a per-monster retail battle SFX clip from <c>BTL/BTLMON.BIN</c> (<c>sub[0..3]</c> <c>SShd</c>) paired
    /// with its exact <c>BTL/BTLSE.BIN</c> ADPCM body (<c>sub[7] + 324..330</c>, <c>SCUS_972.03 0x0016B0FC..0x0016B42C</c>).
    /// </summary>
    public AudioStreamWav? LoadMonsterSfxClip(int monsterId, int slot = 0, int track = 0)
    {
        var key = (monsterId, slot, track);
        if (_monsterSfxCache.TryGetValue(key, out AudioStreamWav? cached)) return cached;
        AudioStreamWav? wav = null;
        if (Monsters is { } monsters && LoadExecutableBytes() is { } exe)
        {
            string monPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3MonsterArchive.File);
            string sePath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3SfxBank.BattleSfxFile);
            if (File.Exists(monPath) && File.Exists(sePath))
            {
                using FileStream monStream = File.OpenRead(monPath);
                using FileStream seStream = File.OpenRead(sePath);
                if (monsters.LoadSfxBank(monStream, seStream, seStream.Length, exe, monsterId, slot) is { } bank)
                    wav = DecodeFirstNonEmptyTrack(bank, track);
            }
        }
        _monsterSfxCache[key] = wav;
        return wav;
    }

    /// <summary>
    /// Decodes a per-action retail battle SFX clip (Arcana spells, Force abilities, monster skills) from
    /// <c>BTL/BTLODT.BIN</c> (<c>ActionRecord.BattleEffectOdtIndex</c>, <c>0x002E95F0</c>) paired with
    /// <c>BTL/BTLSE.BIN[ActionRecord.SfxBankId]</c> (<c>SCUS_972.03 0x0016C6E8</c>).
    /// </summary>
    public AudioStreamWav? LoadBattleActionSfxClip(int actionId, int track = 0)
    {
        var key = (actionId, track);
        if (_actionSfxCache.TryGetValue(key, out AudioStreamWav? cached)) return cached;
        AudioStreamWav? wav = null;
        if (Executable?.Action(actionId) is { BattleEffectOdtIndex: >= 0, SfxBankId: > 0 } act && LoadExecutableBytes() is { } exe)
        {
            string odtPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3BattleArenaArchive.BattleObjectFile);
            string sePath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3SfxBank.BattleSfxFile);
            if (File.Exists(odtPath) && File.Exists(sePath))
            {
                using FileStream odtStream = File.OpenRead(odtPath);
                using FileStream seStream = File.OpenRead(sePath);
                if (Wild3BattleArenaArchive.LoadBattleEffectSfxBank(exe, odtStream, odtStream.Length, seStream, seStream.Length, act.BattleEffectOdtIndex, act.SfxBankId) is { } bank)
                    wav = DecodeFirstNonEmptyTrack(bank, track);
            }
        }
        _actionSfxCache[key] = wav;
        return wav;
    }

    private AudioStreamWav? DecodeFirstNonEmptyTrack(Wild3SfxBank bank, int preferredTrack)
    {
        if (DecodeSfxTrack(bank, preferredTrack) is { } preferred) return preferred;
        int count = bank.HasSshd ? bank.Tracks.Count : bank.Clips.Count;
        for (int i = 0; i < count; i++)
        {
            if (i == preferredTrack) continue;
            if (DecodeSfxTrack(bank, i) is { } found) return found;
        }
        return null;
    }

    /// <summary>Decodes one system UI/fanfare sound effect track from <c>SYS/SYS.BIN</c> block 12 <c>SShd</c>.</summary>
    public AudioStreamWav? LoadSfxClip(int trackIndex) =>
        DecodeSfxTrack(SfxBank, trackIndex);

    private readonly Dictionary<(int Slice, int BucketX, int BucketZ), ArrayMesh?> _stageArenaMeshCache = [];
    private readonly Dictionary<int, ArrayMesh?> _overworldLandmarkMeshCache = [];
    private readonly Dictionary<(int Track, int MaxSec), AudioStreamWav> _bgmCache = [];

    /// <summary>
    /// Decodes a continuous 3×3 tile patch of Planet Filgaia's real 16×16 (<c>25,600 × 25,600</c>) 3D Overworld
    /// terrain from <c>STG/STGOUT.BIN</c> around <paramref name="focusPos"/>, textured with the sunlit Filgaia
    /// Overworld terrain palette bank (<c>STG/STGMAP.BIN</c> slice 902, textures 1..40).
    /// </summary>
    public ArrayMesh? BuildRetailOverworldTerrainMesh(Vector3? focusPos = null)
    {
        int dtx = focusPos is { } fp0 ? (int)MathF.Floor(fp0.X / 1600f) : 0;
        int dtz = focusPos is { } fp1 ? (int)MathF.Floor(fp1.Z / 1600f) : 0;
        // Anchor the Filgaia starting region on the central Boot Hill / Baskar Colony continent (tile 8,5 -> index 88).
        int centerTx = ((8 + dtx) % 16 + 16) % 16;
        int centerTz = ((5 + dtz) % 16 + 16) % 16;
        var cacheKey = (0, centerTx, centerTz);
        if (_stageArenaMeshCache.TryGetValue(cacheKey, out ArrayMesh? cached)) return cached;
        if (FieldModels is not { } fm || Executable is not { } exe || !File.Exists(MapPath)) return null;
        if (_cachedStgOutBytes is null)
        {
            string outPath = Path.Combine(GlobalRoot, RetailInstallation.DiscFolder, Wild3FieldModelArchive.FieldOutFile);
            if (!File.Exists(outPath)) return null;
            _cachedStgOutBytes = File.ReadAllBytes(outPath);
        }
        if (GetCachedMap() is not { } map) return null;
        // Slice 902 holds all 40 sunlit Filgaia Overworld terrain textures (1..40: golden sand, canyon rock, plateaus, Sea of Sand).
        int texSlice = map.Slices.Count > 902 ? 902 : 0;
        var texMap = GetCachedStageTextureMap(map, texSlice);
        var selectedParts = new List<Wild3StageModelPart>();
        for (int oz = -1; oz <= 1; oz++)
        {
            for (int ox = -1; ox <= 1; ox++)
            {
                int tx = ((centerTx + ox) % 16 + 16) % 16;
                int tz = ((centerTz + oz) % 16 + 16) % 16;
                int tileIdx = tz * 16 + tx;
                if (fm.DecodeOutTileWithMaterials(_cachedStgOutBytes, tileIdx) is not { } tileModel) continue;
                foreach (Wild3StageModelPart part in tileModel.Parts)
                    if (!part.IsAdditive && part.Mesh.TriangleCount > 0)
                        selectedParts.Add(part);
            }
        }
        ArrayMesh? built = BuildStagePartsArrayMesh(selectedParts, texMap);
        if (_stageArenaMeshCache.Count >= 8) _stageArenaMeshCache.Clear();
        _stageArenaMeshCache[cacheKey] = built;
        return built;
    }

    private Dictionary<int, (ImageTexture Tex, bool HasAlpha, bool HasSemiAlpha)> GetCachedStageTextureMap(Wild3Map map, int sliceIndex)
    {
        if (_stageTextureMapCache.TryGetValue(sliceIndex, out var cached)) return cached;
        if (_stageTextureMapCache.Count >= 4) _stageTextureMapCache.Clear();
        var built = BuildStageTextureMap(map, sliceIndex);
        _stageTextureMapCache[sliceIndex] = built;
        return built;
    }

    private static Dictionary<int, (ImageTexture Tex, bool HasAlpha, bool HasSemiAlpha)> BuildStageTextureMap(Wild3Map map, int sliceIndex)
    {
        var texMap = new Dictionary<int, (ImageTexture Tex, bool HasAlpha, bool HasSemiAlpha)>();
        foreach (Wild3StageTexture st in map.DecodeStageTexturesByIndex(sliceIndex))
        {
            bool hasAlpha = false, hasSemiAlpha = false;
            byte[] px = st.RgbaPixels;
            for (int pi = 3; pi < px.Length; pi += 4)
            {
                byte a = px[pi];
                if (a < 250) { hasAlpha = true; if (a > 12) { hasSemiAlpha = true; break; } }
            }
            var img = Image.CreateFromData(st.Width, st.Height, false, Image.Format.Rgba8, px);
            texMap[st.Index] = (ImageTexture.CreateFromImage(img), hasAlpha, hasSemiAlpha);
        }
        return texMap;
    }

    private static ArrayMesh? BuildStagePartsArrayMesh(
        IReadOnlyList<Wild3StageModelPart> selectedParts,
        Dictionary<int, (ImageTexture Tex, bool HasAlpha, bool HasSemiAlpha)> texMap)
    {
        var am = new ArrayMesh();
        int surfIdx = 0;
        foreach (Wild3StageModelPart part in selectedParts)
        {
            Wild3StageMesh mesh = part.Mesh;
            int vCount = mesh.TriangleCount * 3;
            var verts = new Vector3[vCount];
            var norms = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            var cols = new Color[vCount];
            for (int t = 0; t < mesh.TriangleCount; t++)
            {
                Wild3StageMesh.Corner c0 = mesh.Corners[mesh.Triangles[t * 3]];
                Wild3StageMesh.Corner c1 = mesh.Corners[mesh.Triangles[t * 3 + 1]];
                Wild3StageMesh.Corner c2 = mesh.Corners[mesh.Triangles[t * 3 + 2]];
                Vector3 v0 = new(c0.Place.X, -c0.Place.Y, c0.Place.Z);
                Vector3 v1 = new(c1.Place.X, -c1.Place.Y, c1.Place.Z);
                Vector3 v2 = new(c2.Place.X, -c2.Place.Y, c2.Place.Z);
                Vector3 n = (v2 - v0).Cross(v1 - v0);
                n = n.LengthSquared() > 1e-6f ? n.Normalized() : Vector3.Up;
                for (int c = 0; c < 3; c++)
                {
                    int pci = c > 0 ? (3 - c) : c;
                    Wild3StageMesh.Corner pt = mesh.Corners[mesh.Triangles[t * 3 + pci]];
                    int vi = t * 3 + c;
                    verts[vi] = new Vector3(pt.Place.X, -pt.Place.Y, pt.Place.Z);
                    norms[vi] = n;
                    uvs[vi] = new Vector2(pt.Texture.X, pt.Texture.Y);
                    cols[vi] = new Color(
                        Math.Clamp(pt.Colour.X / 128f, 0.50f, 1.35f),
                        Math.Clamp(pt.Colour.Y / 128f, 0.50f, 1.35f),
                        Math.Clamp(pt.Colour.Z / 128f, 0.50f, 1.35f),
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
                Roughness = 0.78f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            };
            if (texMap.TryGetValue(part.TextureIndex, out var ti))
            {
                mat.AlbedoTexture = ti.Tex;
                if (ti.HasSemiAlpha) mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                else if (ti.HasAlpha) { mat.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor; mat.AlphaScissorThreshold = 0.35f; }
            }
            am.SurfaceSetMaterial(surfIdx++, mat);
        }
        return surfIdx > 0 ? am : null;
    }

    /// <summary>
    /// Builds a textured, cel-shaded 3D battle arena mesh directly from the static room/terrain models of
    /// <c>STG/STGMAP.BIN</c> slice <paramref name="sliceIndex"/>. For the Filgaia Overworld (<c>slice 0</c>),
    /// decodes the local 3×3 Planet Filgaia terrain tiles directly from <c>STG/STGOUT.BIN</c>.
    /// </summary>
    public ArrayMesh? BuildRetailStageArenaMesh(int sliceIndex, Vector3? focusPos = null)
    {
        if (sliceIndex < 0) return null;
        if (sliceIndex == 0) return BuildRetailOverworldTerrainMesh(focusPos);
        var cacheKey = (sliceIndex, 0, 0);
        if (_stageArenaMeshCache.TryGetValue(cacheKey, out ArrayMesh? cached)) return cached;
        if (GetCachedMap() is not { } map) return null;
        if (sliceIndex >= map.Slices.Count) return null;
        Wild3MapSlice sl = map.Slices[sliceIndex];
        IReadOnlyList<Wild3StageModel> sms = map.StageModels(sl);
        if (sms.Count == 0) { _stageArenaMeshCache[cacheKey] = null; return null; }
        var texMap = BuildStageTextureMap(map, sliceIndex);
        var selectedParts = new List<Wild3StageModelPart>();
        foreach (Wild3StageModel sm in sms)
        {
            if (!sm.IsStaticRoom || sm.Parts.Count == 0) continue;
            foreach (Wild3StageModelPart part in sm.Parts)
                if (!part.IsAdditive && part.Mesh.TriangleCount > 0)
                    selectedParts.Add(part);
        }
        ArrayMesh? built = BuildStagePartsArrayMesh(selectedParts, texMap);
        if (_stageArenaMeshCache.Count >= 8) _stageArenaMeshCache.Clear();
        _stageArenaMeshCache[cacheKey] = built;
        return built;
    }

    /// <summary>
    /// Decodes a retail Filgaia Overworld landmark 3D model (<paramref name="poolModel"/> = <c>7 + ModelSlot</c>)
    /// directly from <c>STG/STGMAP.BIN</c> slice <c>0</c> with its decoded LZSS stage textures.
    /// </summary>
    public ArrayMesh? LoadOverworldLandmarkMesh(int poolModel)
    {
        if (poolModel < 0) return null;
        if (_overworldLandmarkMeshCache.TryGetValue(poolModel, out ArrayMesh? cached)) return cached;
        if (GetCachedMap() is not { } map) return null;
        if (map.Slices.Count == 0) return null;
        Wild3MapSlice sl = map.Slices[0];
        var texMap = GetCachedStageTextureMap(map, 0);
        var parts = new List<Wild3StageModelPart>();
        foreach (Wild3StageModel sm in map.StageModels(sl))
        {
            if (sm.PoolModel != poolModel) continue;
            foreach (Wild3StageModelPart p in sm.Parts)
                if (!p.IsAdditive && p.Mesh.TriangleCount > 0)
                    parts.Add(p);
        }
        ArrayMesh? built = parts.Count > 0 ? BuildStagePartsArrayMesh(parts, texMap) : null;
        _overworldLandmarkMeshCache[poolModel] = built;
        return built;
    }

    /// <summary>Decodes up to <paramref name="maxSeconds"/> of a retail BGM track into a Godot <see cref="AudioStreamWav"/>.</summary>
    public AudioStreamWav? LoadBgmTrack(int trackIndex, int maxSeconds = 0)
    {
        if (_bgmCache.TryGetValue((trackIndex, maxSeconds), out AudioStreamWav? cached)) return cached;
        if (Bgm is not { } bgm || !File.Exists(BgmPath)) return null;
        using FileStream stream = File.OpenRead(BgmPath);
        Wild3BgmDecoded decoded = bgm.DecodeTrackWithLoop(stream, trackIndex, maxSeconds);
        if (decoded.Pcm16Stereo.Length == 0) return null;
        var wav = new AudioStreamWav
        {
            Data = decoded.Pcm16Stereo,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = decoded.SampleRate,
            Stereo = true,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
            LoopBegin = decoded.LoopStartSample,
            LoopEnd = decoded.LoopEndSample,
        };
        if (_bgmCache.Count >= 12) _bgmCache.Clear();
        _bgmCache[(trackIndex, maxSeconds)] = wav;
        return wav;
    }

    public override void _ExitTree()
    {
        if (GetNodeOrNull<Wol.Engine.Audio.AudioDirector>("/root/AudioDirector") is { } audio)
        {
            audio.DiscardSuspendedMusic();
            audio.StopMusic();
            for (int ch = 0; ch < 8; ch++) audio.StopSound(ch);
        }
        _stageArenaMeshCache.Clear();
        _overworldLandmarkMeshCache.Clear();
        _stageTextureMapCache.Clear();
        _cachedMap = null;
        foreach (AudioStreamWav wav in _bgmCache.Values) wav.Dispose();
        _bgmCache.Clear();
        foreach (AudioStreamWav? wav in _sfxTrackCache.Values) wav?.Dispose();
        _sfxTrackCache.Clear();
        foreach (AudioStreamWav? wav in _monsterSfxCache.Values) wav?.Dispose();
        _monsterSfxCache.Clear();
        foreach (AudioStreamWav? wav in _actionSfxCache.Values) wav?.Dispose();
        _actionSfxCache.Clear();
        _icons.Clear();
        _commandIcons.Clear();
        _dimmedCommandIcons.Clear();
        _sysPictures.Clear();
        _continueBannerTex = null;
        _battleCameraCache.Clear();
        _battleMaps.Clear();
        _battleMapTextures.Clear();
        _sliceNpcMeshes.Clear();
        _sliceNpcFrames.Clear();
        _drifterStageAnimCache.Clear();
        _drifterSliceAnimCache.Clear();
        _dynamicTileCache.Clear();
        _cachedStgAnmBytes = null;
        _drifterOverworldAnimCache.Clear();
        _cachedOutAnmBytes = null;
        _sliceTextures.Clear();
        _meshJoints.Clear();
        _virginiaSeatedMesh = null;
        Array.Clear(_drifterMeshes);
        Array.Clear(_drifterWalkFrames);
        Array.Clear(_drifterIdleFrames);
        Array.Clear(_drifterRunFrames);
        Array.Clear(_drifterBattleClips);
        Array.Clear(_drifterHorsebackClips);
        _drifterArmsTex = null;
        _drifterArmsMat = null;
        Array.Clear(_drifterHorseTex);
        Array.Clear(_drifterHorseMat);
        _battleFireballTex = null;
        _battleStatusIconTex = null;
        _battleGuardMuzzleTex = null;
        _battleGunsmokeTex = null;
        _battleFirePillarTex = null;
        _battleGlowLightTex = null;
        _celSketchPass = null;
        _celSketchShader = null;
        _celSketchAlphaShader = null;
        _battleSkyIceTex = null;
        _sysOverlaySheets.Clear();
        _battleSpriteBanks.Clear();
        _battleOverlayCueCache.Clear();
        _battleMapProgramInfoCache.Clear();
        Array.Clear(_battleChestTex);
        _battleChestFrames = null;
        Array.Clear(_drifterFacialTiles);
        _monsterAnimIdFrames.Clear();
        _softShadowMat = null;
        _battleOdtVfxFrames.Clear();
        _battleOdtVfxTextures.Clear();
        Array.Clear(_guardianSummonFrames);
        Array.Clear(_drifterToolFrames);
        Array.Clear(_stgObjFrames);
    }
}
