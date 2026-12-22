// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Godot;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// Interactive retail <c>OpSubsystem</c> (<c>0x21</c>, <c>SCUS_972.03 0x1770A0</c>) overlays and exact
/// <c>V[0..9]</c> script-register return contracts for:
/// <list type="bullet">
///   <item>1: Retail 8-plot / 8-crop Secret Garden (<c>0x272160</c>, Stage 12 <c>0x8EFDA</c> -> <c>V[1]=99</c>).</item>
///   <item>4: Rolling Stone Music Box / Sound Test (<c>0x27761C</c>, Stage 01 <c>0xAA37B</c>).</item>
///   <item>6: 40-part Sandcraft Parts Research &amp; Equip (<c>0x295330</c>, Stage 07 <c>0xE337C</c> / <c>0xE339E</c>).</item>
///   <item>7: Guardian Lord Medium Vitalize (<c>0x29D91C</c>, Stage 16 <c>0xD55D6</c> -> flags <c>1976..1983</c>, <c>V[1]=99</c>).</item>
///   <item>8: Gunner's Heaven Arena (<c>0x29DC80..0x29DFCC</c>, Stage 10 <c>0xAECBF</c> -> <c>V[9]=league|99</c>, <c>V[8]=fee</c>).</item>
///   <item>9: Filgaia 6-Station Train Network (<c>0x29E640..0x29EA0C</c>, Stage 11 <c>0x98A03</c> -> <c>V[2]=dest</c>, <c>V[3]=fare</c>, <c>V[9]=99|98</c>).</item>
///   <item>10: EX File (<c>0x2A7504</c>, Stage 72 <c>0x05C0F</c>).</item>
/// </list>
/// </summary>
public partial class StageScene
{
    private static readonly Wild3ExUnlock[] ExFileUnlockOrder =
    [
        Wild3ExUnlock.SoundTest,
        Wild3ExUnlock.MonsterEncyclopedia,
        Wild3ExUnlock.ArtGallery,
        Wild3ExUnlock.EventTheater,
        Wild3ExUnlock.MiniGames,
        Wild3ExUnlock.ExtraBosses,
        Wild3ExUnlock.NewGamePlus,
        Wild3ExUnlock.Costumes,
    ];

    private static readonly string[] DefaultVitalizeMediumNames =
    [
        "Terra Roar", "Aqua Wisp", "Fiery Rage", "Gale Claw",
        "Moon Spark", "Flash Hit", "Lucky Hand", "Cosmic Cog",
        "Love Charm", "Brave Seal", "Hope Shard", "Lust Jaw",
    ];

    private PanelContainer? _subsystemPanel;
    private Label? _subsystemLabel;
    private int _activeSubsystemId = -1;
    private int _subsystemMode;
    private int _subsystemSelection;
    private int _subsystemCropSelection;
    private int _subsystemVitalizeFirst = -1;
    private int _subsystemTrainOrigin;
    private bool _subsystemOpenedByScript;
    private bool _subsystemCommitted;
    private string _subsystemStatus = "";
    private bool _musicBoxPlaying;
    private float _musicBoxElapsed;
    private float _musicBoxDuration;
    private readonly string[] _scriptVoicePrompts = new string[10];

    private string RetailMemCardLabel(int index, string fallback) =>
        _content.Executable is { MemoryCardLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private string RetailMemCardManageLabel(int index, string fallback) =>
        _content.Executable is { MemoryCardManageLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private string ScriptVoiceOr(int slot, string fallback) =>
        slot >= 0 && slot < _scriptVoicePrompts.Length && _scriptVoicePrompts[slot].Length > 0
            ? _scriptVoicePrompts[slot] : fallback;

    private string RetailGardenLabel(int index, string fallback) =>
        _content.Executable is { NameEntryAndGardenLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private string RetailMgtLabel(int index, string fallback) =>
        _content.Executable is { MediumGunnerTrainLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private string RetailSandcraftDockLabel(int index, string fallback) =>
        _content.Executable is { SandcraftDockLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    /// <summary>True while a dedicated retail <c>OpSubsystem</c> overlay (1, 4, 6, 7, 8, 9, or 10) is visible.</summary>
    public bool SubsystemOverlayOpen => _subsystemPanel is { Visible: true };

    /// <summary>Retail subsystem ID currently open (1, 4, 6, 7, 8, 9, or 10), or -1 if closed.</summary>
    public int ActiveSubsystemId => SubsystemOverlayOpen ? _activeSubsystemId : -1;

    /// <summary>Current cursor selection index inside the active retail subsystem overlay.</summary>
    public int SubsystemSelectionIndex => _subsystemSelection;

    /// <summary>Current sub-mode (e.g. Sandcraft Research=0 vs Equip=1) or crop cursor inside the active subsystem.</summary>
    public int SubsystemModeIndex => _activeSubsystemId == 1 ? _subsystemCropSelection : _subsystemMode;

    /// <summary>Status message displayed at the bottom of the active retail subsystem overlay.</summary>
    public string SubsystemStatus => _subsystemStatus;

    /// <summary>Rendered body text of the active retail subsystem overlay.</summary>
    public string SubsystemBodyText => _subsystemLabel?.Text ?? "";

    /// <summary>Opens the dedicated interactive retail overlay for <paramref name="subsystemId"/> (1, 4, 6, 7, 8, 9, or 10).</summary>
    public void OpenRetailSubsystem(int subsystemId, bool fromScript = false)
    {
        if (_subsystemPanel is null || _subsystemLabel is null) return;
        if (_campPanel is { Visible: true })
        {
            _campPanel.Visible = false;
            _audio?.FadeMusic(_content.EffectiveBgmVolumeLinear, ticks: 1);
            _audio?.AdvancePresentation();
        }
        if (_worldMapPanel is not null) _worldMapPanel.Visible = false;
        if (ShopOpen) CloseShop();
        if (_chapterCard is not null) _chapterCard.Visible = false;
        _chapterCardTimer = 0f;

        _activeSubsystemId = subsystemId;
        _subsystemOpenedByScript = fromScript;
        _subsystemCommitted = false;
        _subsystemSelection = 0;
        _subsystemCropSelection = 0;
        _subsystemVitalizeFirst = -1;
        Array.Clear(_scriptVoicePrompts);
        if (fromScript && subsystemId is 5 or 10)
            for (int vi = 0; vi < _scriptVoicePrompts.Length; vi++)
                _scriptVoicePrompts[vi] = ReadScriptVoiceString(60 + vi);
        _subsystemStatus = fromScript && subsystemId == 5 && _scriptVoicePrompts[1].Length > 0
            ? _scriptVoicePrompts[1]
            : "";
        _subsystemMode = subsystemId switch
        {
            2 => ReadScriptRegister(1) == 1 ? 1 : 0, // 0=Save, 1=Load
            5 => Math.Clamp(_content.World.ActiveLeaderIndex, 0, Math.Max(0, _content.World.Party.Count - 1)),
            6 => ReadScriptRegister(1) == 1 ? 1 : 0, // 0=Parts Research, 1=Equip
            _ => 0,
        };
        if (subsystemId == 9)
        {
            int regOrigin = ReadScriptRegister(1);
            _subsystemTrainOrigin = regOrigin >= 0 && regOrigin < Wild3Executable.TrainStationCount
                ? regOrigin
                : Math.Clamp(_content.World.CurrentTrainStation, 0, Wild3Executable.TrainStationCount - 1);
            if (_subsystemTrainOrigin < 0) _subsystemTrainOrigin = 0;
        }

        _subsystemPanel.Visible = true;
        EnsureMenuVisibleAboveFade(_subsystemPanel);
        PlayRetailUiSfx(Wild3Executable.UiWindowOpenSfxId);
        RefreshSubsystemOverlay();
    }

    /// <summary>
    /// Closes the active retail subsystem overlay and writes its retail <c>SCUS_972.03</c> exit register contract
    /// (<c>V[1]=99</c> for Secret Garden / Medium Vitalize, <c>V[9]=99</c> on Gunner's Heaven cancel, <c>V[9]=98</c> on Train cancel).
    /// </summary>
    public void CloseRetailSubsystem(bool cancelled = true)
    {
        if (!SubsystemOverlayOpen) return;
        switch (_activeSubsystemId)
        {
            case 1:
                // Stage 12 0x8F9E0: jz !(V[1] == 99) exits the Secret Garden script loop.
                WriteScriptRegister(1, 99);
                break;
            case 7:
                // Stage 16 0xD5744: jz !(V[1] == 99) exits the Guardian Lord Medium Vitalize loop.
                WriteScriptRegister(1, 99);
                break;
            case 8:
                // Stage 10 0xAECC1: jz !(V[9] == 99) cancels Gunner's Heaven Arena entry.
                if (cancelled && !_subsystemCommitted) WriteScriptRegister(9, 99);
                break;
            case 9:
                // Stage 11 0x98A88: jz !(V[9] == 98) cancels Train Network departure.
                if (cancelled && !_subsystemCommitted) WriteScriptRegister(9, 98);
                break;
        }
        if (_subsystemPanel is not null) _subsystemPanel.Visible = false;
        _activeSubsystemId = -1;
        _subsystemOpenedByScript = false;
        _subsystemVitalizeFirst = -1;
        _musicBoxPlaying = false;
        _musicBoxElapsed = 0f;
        _musicBoxDuration = 0f;
        PlayRetailUiSfx(cancelled ? Wild3Executable.UiCancelSfxId : Wild3Executable.UiConfirmSfxId);
    }

    /// <summary>Moves the primary selection cursor by <paramref name="delta"/> inside the active retail subsystem.</summary>
    public int SelectSubsystemEntry(int delta)
    {
        if (!SubsystemOverlayOpen) return -1;
        int count = GetSubsystemItemCount();
        if (count <= 0) return 0;
        _subsystemSelection = ((_subsystemSelection + delta) % count + count) % count;
        _subsystemStatus = "";
        PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        RefreshSubsystemOverlay();
        return _subsystemSelection;
    }

    /// <summary>Cycles secondary selection (Secret Garden crop 0..7 or Sandcraft Research/Equip mode).</summary>
    public int CycleSubsystemSubMode(int delta)
    {
        if (!SubsystemOverlayOpen) return 0;
        if (_activeSubsystemId == 1)
        {
            _subsystemCropSelection = ((_subsystemCropSelection + delta) % Wild3World.RetailGardenCropCount + Wild3World.RetailGardenCropCount) % Wild3World.RetailGardenCropCount;
            _subsystemStatus = "";
            RefreshSubsystemOverlay();
            return _subsystemCropSelection;
        }
        if (_activeSubsystemId == 2)
        {
            _subsystemMode = ((_subsystemMode + delta) % 2 + 2) % 2;
            _subsystemStatus = "";
            RefreshSubsystemOverlay();
            return _subsystemMode;
        }
        if (_activeSubsystemId is 4 or 6)
        {
            _subsystemMode = ((_subsystemMode + delta) % 3 + 3) % 3;
            _subsystemStatus = "";
            RefreshSubsystemOverlay();
            return _subsystemMode;
        }
        if (_activeSubsystemId == 5 && _content.World.Party.Count > 0)
        {
            int pc = _content.World.Party.Count;
            _subsystemMode = ((_subsystemMode + delta) % pc + pc) % pc;
            _subsystemStatus = "";
            RefreshSubsystemOverlay();
            return _subsystemMode;
        }
        return 0;
    }

    /// <summary>Executes the primary confirm action (<c>Circle</c>/<c>Enter</c>) for the active retail subsystem.</summary>
    public bool ConfirmSubsystemEntry()
    {
        if (!SubsystemOverlayOpen) return false;
        return _activeSubsystemId switch
        {
            1 => ConfirmSecretGardenSow(),
            2 => ConfirmMemoryCardAction(),
            4 => ConfirmMusicBoxPlay(),
            5 => ConfirmArmMeisterUpgrade(),
            6 => ConfirmSandcraftAction(),
            7 => ConfirmMediumVitalize(),
            8 => ConfirmGunnerLeague(),
            9 => ConfirmTrainDestination(),
            10 => ConfirmExFileUnlock(),
            _ => false,
        };
    }

    /// <summary>Executes the secondary action (<c>Square</c>: Garden harvest, Music Box stop, Sandcraft mode toggle).</summary>
    public bool SecondarySubsystemAction()
    {
        if (!SubsystemOverlayOpen) return false;
        switch (_activeSubsystemId)
        {
            case 1:
            {
                int harvested = _content.World.HarvestRetailGarden();
                _subsystemStatus = harvested > 0
                    ? $"Harvested {harvested} item(s) from the Secret Garden!"
                    : "No ripe Secret Garden stock ready to harvest yet.";
                PlayRetailUiSfx(harvested > 0 ? Wild3Executable.ItemGetSfxId : Wild3Executable.UiErrorSfxId);
                RefreshSubsystemOverlay();
                return harvested > 0;
            }
            case 2:
                CycleSubsystemSubMode(1);
                return true;
            case 4:
                _audio?.StopMusic();
                _musicBoxPlaying = false;
                _musicBoxElapsed = 0f;
                _subsystemStatus = "Stopped BGM playback.";
                PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
                RefreshSubsystemOverlay();
                return true;
            case 5:
            {
                // SCUS_972.03 0x00292938..0x00292AC8: ARM Meister Initialize Upgrade resets ONLY the selected stat back to its
                // level-0 ArmTuneUpTable baseline, freeing its upgrade slots out of 15 with 0 Gella refunded.
                int slot = Math.Clamp(_subsystemMode, 0, Math.Max(0, _content.World.Party.Count - 1));
                Wild3ArmStat stat = ArmMeisterStats[Math.Clamp(_subsystemSelection, 0, ArmMeisterStats.Length - 1)];
                bool reset = _content.World.ResetArmStat(slot, stat, _content.Executable?.ArmTuneUpTable);
                _subsystemStatus = reset
                    ? $"{ScriptVoiceOr(9, $"Initialized ARM {stat}")} (0G refunded)"
                    : ScriptVoiceOr(4, $"No ARM {stat} upgrades to initialize.");
                PlayRetailUiSfx(reset ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
                RefreshSubsystemOverlay();
                return reset;
            }
            case 6:
                CycleSubsystemSubMode(1);
                return true;
            case 7:
                if (_subsystemVitalizeFirst >= 0)
                {
                    _subsystemVitalizeFirst = -1;
                    _subsystemStatus = "Cleared first Medium selection.";
                    PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
                    RefreshSubsystemOverlay();
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>Executes the tertiary action (<c>L1</c>/<c>R1</c>: Secret Garden breed/grow, or Sandcraft Dock Repair Ship / Select Crew).</summary>
    public bool TertiarySubsystemAction(bool advanceCycle = false)
    {
        if (!SubsystemOverlayOpen) return false;
        if (_activeSubsystemId == 2)
        {
            int slot = Math.Clamp(_subsystemSelection, 0, RetailContent.SaveSlotCount - 1);
            if (!advanceCycle)
            {
                int dst = (slot + 1) % RetailContent.SaveSlotCount;
                bool copied = _content.CopySaveSlot(slot, dst);
                _subsystemStatus = copied
                    ? $"{RetailMemCardManageLabel(5, "Copying saved data.")} (Slot {slot + 1} -> Slot {dst + 1})"
                    : $"{RetailMemCardManageLabel(7, "Failed to copy saved data.")} (Slot {slot + 1} empty)";
                PlayRetailUiSfx(copied ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
                RefreshSubsystemOverlay();
                return copied;
            }
            bool deleted = _content.DeleteSaveSlot(slot);
            _subsystemStatus = deleted
                ? $"{RetailMemCardManageLabel(6, "Deleting saved data.")} (Slot {slot + 1})"
                : $"{RetailMemCardManageLabel(8, "Failed to delete saved data.")} (Slot {slot + 1} empty)";
            PlayRetailUiSfx(deleted ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return deleted;
        }
        if (_activeSubsystemId == 6)
        {
            if (advanceCycle)
            {
                if (_content.World.Party.Count == 0) return false;
                int leader = Math.Clamp(_content.World.ActiveLeaderIndex, 0, _content.World.Party.Count - 1);
                int nextStation = _content.World.CycleSandcraftStation(leader);
                string crewLbl = _content.Executable is { ShopAndServiceLabels.Count: > 20 } ? _content.Executable.ShopAndServiceLabels[20] : "Select Crew";
                string stName = RetailSandcraftDockLabel(3 + Math.Clamp(nextStation, 0, 3), Wild3World.SandcraftStationNames[Math.Clamp(nextStation, 0, 3)]);
                _subsystemStatus = $"{crewLbl}: {_content.World.Party[leader].Name} -> {stName}.";
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshSubsystemOverlay();
                return true;
            }
            string repairLbl = RetailSandcraftDockLabel(2, "Repair Ship");
            int cost = _content.World.SandcraftRepairCost(_content.Executable);
            if (_content.World.SandcraftHp >= _content.World.SandcraftMaxHp)
            {
                _subsystemStatus = $"{repairLbl}: Sandcraft hull is already at 100%.";
                PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
                RefreshSubsystemOverlay();
                return false;
            }
            if (!_content.World.TryRepairSandcraftShip(out int gellaSpent, out int healed, _content.Executable))
            {
                _subsystemStatus = $"{repairLbl}: Need {cost} Gella to repair Sandcraft hull.";
                PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
                RefreshSubsystemOverlay();
                return false;
            }
            _subsystemStatus = $"{repairLbl}: Sandcraft repaired to 100% (+{healed} HP, -{gellaSpent} Gella)!";
            PlayRetailUiSfx(Wild3Executable.RecoverySaveSfxId);
            RefreshSubsystemOverlay();
            return true;
        }
        if (_activeSubsystemId != 1) return false;
        if (advanceCycle)
        {
            int ready = _content.World.AdvanceRetailGarden(1);
            _subsystemStatus = ready > 0
                ? $"Secret Garden advanced (+1 cycle): {ready} crop harvest(s) matured!"
                : "Secret Garden advanced (+1 cycle).";
            RefreshSubsystemOverlay();
            return true;
        }
        bool bred = _content.World.BreedRetailGardenCrop(_subsystemCropSelection);
        string cropName = RetailGardenCropName(_subsystemCropSelection);
        _subsystemStatus = bred
            ? $"Cross-bred {cropName}! Harvest rate increased."
            : $"Cannot breed {cropName} (need 1 in inventory or already at 100%).";
        PlayRetailUiSfx(bred ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshSubsystemOverlay();
        return bred;
    }

    private bool HandleSubsystemInput(InputEvent @event)
    {
        if (!SubsystemOverlayOpen) return false;
        if (@event.IsActionPressed("ps_triangle") || @event.IsActionPressed("ps_cross") || @event is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            CloseRetailSubsystem(cancelled: true);
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (@event.IsActionPressed("ps_up")) { SelectSubsystemEntry(-1); GetViewport().SetInputAsHandled(); return true; }
        if (@event.IsActionPressed("ps_down")) { SelectSubsystemEntry(1); GetViewport().SetInputAsHandled(); return true; }
        if (@event.IsActionPressed("ps_left")) { CycleSubsystemSubMode(-1); GetViewport().SetInputAsHandled(); return true; }
        if (@event.IsActionPressed("ps_right")) { CycleSubsystemSubMode(1); GetViewport().SetInputAsHandled(); return true; }
        if (@event.IsActionPressed("ps_circle") || @event is InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter })
        {
            ConfirmSubsystemEntry();
            GetViewport().SetInputAsHandled();
            return true;
        }
        if (@event.IsActionPressed("ps_square")) { SecondarySubsystemAction(); GetViewport().SetInputAsHandled(); return true; }
        if (@event.IsActionPressed("ps_l1")) { TertiarySubsystemAction(advanceCycle: false); GetViewport().SetInputAsHandled(); return true; }
        if (@event.IsActionPressed("ps_r1")) { TertiarySubsystemAction(advanceCycle: true); GetViewport().SetInputAsHandled(); return true; }
        return true;
    }

    private int GetSubsystemItemCount() => _activeSubsystemId switch
    {
        1 => Wild3World.RetailGardenPlotCount,
        2 => RetailContent.SaveSlotCount,
        4 => Wild3BgmArchive.TrackCount,
        5 => 5,
        6 => _content.Executable?.SandcraftParts.Count ?? 0,
        7 => Wild3World.GoldenMediumCount,
        8 => 3,
        9 => Math.Min(5, _content.Executable?.TrainStations.Count ?? 0),
        10 => ExFileUnlockOrder.Length,
        _ => 0,
    };

    private bool ConfirmSecretGardenSow()
    {
        bool ok = _content.World.SowRetailGardenCrop(_subsystemSelection, _subsystemCropSelection);
        string cropName = RetailGardenCropName(_subsystemCropSelection);
        _subsystemStatus = ok
            ? $"Planted {cropName} in Flower Bed #{_subsystemSelection + 1}!"
            : $"Could not plant {cropName} in Bed #{_subsystemSelection + 1} (need 1 seed in inventory).";
        PlayRetailUiSfx(ok ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshSubsystemOverlay();
        return ok;
    }

    private static readonly Wild3ArmStat[] ArmMeisterStats =
    [
        Wild3ArmStat.Shot,
        Wild3ArmStat.Hit,
        Wild3ArmStat.Bullets,
        Wild3ArmStat.Critical,
        Wild3ArmStat.Weight,
    ];

    private bool ConfirmMemoryCardAction()
    {
        int slot = Math.Clamp(_subsystemSelection, 0, RetailContent.SaveSlotCount - 1);
        if (_subsystemMode == 0)
        {
            _content.SaveCampaign(slot);
            _campSaveSlot = slot;
            _subsystemStatus = $"{RetailMemCardLabel(13, "Save complete.")} (Slot {slot + 1})";
            PlayRetailUiSfx(Wild3Executable.RecoverySaveSfxId);
            RefreshSubsystemOverlay();
            return true;
        }
        bool loaded = _content.LoadCampaign(slot);
        _subsystemStatus = loaded
            ? $"{RetailMemCardLabel(16, "Load complete.")} (Slot {slot + 1})"
            : $"{RetailMemCardLabel(17, "Load failed.")} (Slot {slot + 1} is empty)";
        PlayRetailUiSfx(loaded ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshSubsystemOverlay();
        return loaded;
    }

    private bool ConfirmArmMeisterUpgrade()
    {
        if (_content.World.Party.Count == 0) return false;
        int memberSlot = Math.Clamp(_subsystemMode, 0, _content.World.Party.Count - 1);
        Wild3ArmStat stat = ArmMeisterStats[Math.Clamp(_subsystemSelection, 0, ArmMeisterStats.Length - 1)];
        int spent = _content.World.UpgradeArmStat(memberSlot, stat, _content.Executable?.ArmTuneUpTable);
        Wild3PartyMember m = _content.World.Party[memberSlot];
        _subsystemStatus = spent > 0
            ? $"{ScriptVoiceOr(6, $"Tuned {m.Name}'s ARM {stat}")} (-{spent}G, Lv{m.ArmUpgradeLevel}/15)"
            : ScriptVoiceOr(2, $"Cannot tune {m.Name}'s ARM {stat} (maxed or insufficient Gella).");
        PlayRetailUiSfx(spent > 0 ? Wild3Executable.UiConfirmSfxId : Wild3Executable.UiErrorSfxId);
        RefreshSubsystemOverlay();
        return spent > 0;
    }

    private string MusicBoxPlayModeLabel(int mode)
    {
        int idx = Math.Clamp(mode, 0, 2);
        if (_content.Executable is { MusicBoxPlayModeLabels.Count: >= 3 } exe && exe.MusicBoxPlayModeLabels[idx].Length > 0)
            return exe.MusicBoxPlayModeLabels[idx];
        return idx switch { 1 => "Continuous", 2 => "Random", _ => "Single Tune" };
    }

    private bool ConfirmMusicBoxPlay() => PlayMusicBoxTrack(_subsystemSelection, applyRandomStep: _subsystemMode == 2);

    private bool PlayMusicBoxTrack(int requestedTrack, bool applyRandomStep)
    {
        int trackId = ((requestedTrack % Wild3BgmArchive.TrackCount) + Wild3BgmArchive.TrackCount) % Wild3BgmArchive.TrackCount;
        if (applyRandomStep && Wild3BgmArchive.TrackCount > 1)
            trackId = (trackId + 13) % Wild3BgmArchive.TrackCount;
        _subsystemSelection = trackId;
        if (_content.LoadBgmTrack(trackId, maxSeconds: 0) is { } stream && _audio is not null)
        {
            _content.World.UnlockMusicBoxTrack(trackId);
            _audio.PlayMusic(stream, $"bgm:{trackId}", _content.EffectiveBgmVolumeLinear);
            _musicBoxPlaying = true;
            _musicBoxElapsed = 0f;
            _musicBoxDuration = (float)Math.Max(1.0, _content.GetBgmTrackDuration(trackId));
            string label = _content.Bgm?.MusicBoxLabel(trackId) is { } mb ? $" ({mb})" : "";
            _subsystemStatus = $"[{MusicBoxPlayModeLabel(_subsystemMode)}] Playing Retail BGM #{trackId:D3}{label}...";
            RefreshSubsystemOverlay();
            return true;
        }
        _musicBoxPlaying = false;
        _subsystemStatus = $"BGM Track #{trackId:D2} unavailable in current environment.";
        PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        RefreshSubsystemOverlay();
        return false;
    }

    /// <summary>Advances Rolling Stone Music Box playback in <c>Continuous</c> (<c>mode 1</c>) or <c>Random</c> (<c>mode 2</c>) when the current track completes.</summary>
    public bool TickMusicBoxPlayback(float deltaSeconds)
    {
        if (!SubsystemOverlayOpen || _activeSubsystemId != 4 || !_musicBoxPlaying || _subsystemMode == 0)
            return false;
        _musicBoxElapsed += Math.Max(0f, deltaSeconds);
        bool finished = _musicBoxElapsed >= _musicBoxDuration || (_audio is not null && string.IsNullOrEmpty(_audio.MusicKey));
        if (!finished) return false;
        int nextTrack = _subsystemMode == 1
            ? (_subsystemSelection + 1) % Wild3BgmArchive.TrackCount
            : (_subsystemSelection + 13) % Wild3BgmArchive.TrackCount;
        return PlayMusicBoxTrack(nextTrack, applyRandomStep: false);
    }

    private bool ConfirmSandcraftAction()
    {
        if (_content.Executable is not { } exe || _subsystemSelection < 0 || _subsystemSelection >= exe.SandcraftParts.Count)
            return false;
        Wild3SandcraftPartRecord part = exe.SandcraftParts[_subsystemSelection];
        if (_subsystemMode == 0)
        {
            int cost = _content.World.BuySandcraftPart(exe, part.Id);
            if (cost > 0)
            {
                _content.World.SyncSandcraftPartStats(exe);
                _subsystemStatus = $"Developed {part.Name} for {cost} Dragon Fossil(s)!";
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshSubsystemOverlay();
                return true;
            }
            bool alreadyOwned = part.Id < 32 && _content.World.GetSandcraftPartCount(part.Id) > 0;
            _subsystemStatus = alreadyOwned
                ? $"{part.Name} is already developed."
                : $"Cannot develop {part.Name} (need {part.DragonFossilCost} Dragon Fossils).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        if (_subsystemMode == 2)
        {
            // SCUS_972.03 0x00294940..0x00294A68 & 0x002956D0..0x00295724: sell owned non-equipped part for (cost/2) Gella.
            int ownedBefore = _content.World.GetSandcraftPartCount(part.Id);
            int gellaGain = _content.World.SellSandcraftPart(exe, part.Id);
            if (_content.World.GetSandcraftPartCount(part.Id) < ownedBefore)
            {
                _subsystemStatus = $"Sold {part.Name} for {gellaGain} Gella!";
                PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                RefreshSubsystemOverlay();
                return true;
            }
            bool isEquipped = part.Id < 32 && _content.World.GetEquippedSandcraftPart(part.Category) == part.Id;
            _subsystemStatus = isEquipped
                ? $"Cannot sell {part.Name} while equipped."
                : (_content.World.GetSandcraftPartCount(part.Id) <= 0
                    ? $"You do not own {part.Name}."
                    : $"Cannot sell {part.Name} (Gella limit reached).");
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        if (part.Category == Wild3SandcraftCategory.ElementalShell && part.Id is >= 32 and < 40)
        {
            int shellIdx = part.Id - 32;
            if (_content.World.GetSandcraftShellCount(shellIdx) <= 0)
            {
                _subsystemStatus = $"{part.Name} is not yet developed (switch to Parts Research).";
                PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
                RefreshSubsystemOverlay();
                return false;
            }
            _content.World.SelectSandcraftShell(shellIdx);
            string sLabel = exe.SandcraftElementalShellLabels.Count > shellIdx && exe.SandcraftElementalShellLabels[shellIdx].Length > 0
                ? exe.SandcraftElementalShellLabels[shellIdx] : part.Name;
            _subsystemStatus = $"Selected {sLabel} for Main Cannon!";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
            RefreshSubsystemOverlay();
            return true;
        }
        // SCUS_972.03 0x00294A70 & 0x00295948..0x002959A4: Sandcraft Dock permits overweight equips and applies the overweight HP penalty (0x0012EEF0).
        bool equipped = _content.World.EquipSandcraftPart(exe, part.Id, rejectOverweight: false);
        if (equipped)
        {
            var (w, eng, over) = _content.World.ComputeSandcraftLoad(exe);
            int penalty = _content.World.SandcraftOverweightHpPenalty(exe);
            _subsystemStatus = over
                ? $"Equipped {part.Name} ({part.Category})! [OVERWEIGHT {w}/{eng}, -{penalty} Max HP]"
                : $"Equipped {part.Name} ({part.Category})!";
            PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        }
        else
        {
            _subsystemStatus = _content.World.GetSandcraftPartCount(part.Id) <= 0
                ? $"{part.Name} is not yet developed (switch to Parts Research)."
                : $"Cannot equip {part.Name}.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
        }
        RefreshSubsystemOverlay();
        return equipped;
    }

    private bool ConfirmMediumVitalize()
    {
        int idx = Math.Clamp(_subsystemSelection, 0, Wild3World.GoldenMediumCount - 1);
        string name = VitalizeMediumName(idx);
        if (_content.World.IsMediumGolden(idx))
        {
            _subsystemStatus = $"{name} is already awakened to Gold.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        if (_subsystemVitalizeFirst < 0)
        {
            _subsystemVitalizeFirst = idx;
            _subsystemStatus = $"Selected {name}. Choose a second Medium to vitalize.";
            PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
            RefreshSubsystemOverlay();
            return true;
        }
        if (_subsystemVitalizeFirst == idx)
        {
            _subsystemVitalizeFirst = -1;
            _subsystemStatus = $"Deselected {name}.";
            RefreshSubsystemOverlay();
            return true;
        }
        int first = _subsystemVitalizeFirst;
        if (!_content.World.TryVitalizeMediumPair(first, idx))
        {
            _subsystemStatus = "Cannot vitalize that Medium pair.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        _subsystemCommitted = true;
        PlayRetailUiSfx(Wild3Executable.ItemGetSfxId);
        _subsystemStatus = $"{VitalizeMediumName(first)} & {name} awakened to GOLD (+13 stat tier)!";
        CloseRetailSubsystem(cancelled: false);
        return true;
    }

    private bool ConfirmGunnerLeague()
    {
        IReadOnlyList<Wild3GunnerLeague> leagues = _content.World.GetGunnerLeagues();
        if (_subsystemSelection < 0 || _subsystemSelection >= leagues.Count) return false;
        Wild3GunnerLeague league = leagues[_subsystemSelection];
        if (!league.Unlocked)
        {
            _subsystemStatus = $"{league.Name} is locked (requires Flag {league.UnlockFlag}).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        if (!league.CanAfford)
        {
            _subsystemStatus = $"Not enough Gella for {league.Name} (need {league.Fee}G).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        // SCUS_972.03 0x29DF8C / 0x29DFC4: V[9] = league index, V[8] = entry fee.
        // Stage 10 (0xAEEF5) deducts GELLA -= V[8] itself when invoked by script.
        WriteScriptRegister(9, league.Index);
        WriteScriptRegister(8, league.Fee);
        if (!_subsystemOpenedByScript) _content.World.Gella -= league.Fee;
        _subsystemCommitted = true;
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        CloseRetailSubsystem(cancelled: false);
        return true;
    }

    private bool ConfirmTrainDestination()
    {
        if (_content.Executable is not { } exe) return false;
        int limit = Math.Min(5, exe.TrainStations.Count);
        if (_subsystemSelection < 0 || _subsystemSelection >= limit) return false;
        if (_subsystemSelection == _subsystemTrainOrigin)
        {
            _subsystemStatus = "You are already at this station.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        Wild3TrainStationRecord dest = exe.TrainStations[_subsystemSelection];
        if (!_content.World.IsTrainStationUnlocked(exe, _subsystemSelection))
        {
            _subsystemStatus = $"{dest.Name} is not yet unlocked.";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        bool hasDiscount = _content.World.GetItemCount(154) > 0;
        int fare = exe.TrainFare(_subsystemTrainOrigin, _subsystemSelection, hasDiscount);
        if (fare <= 0 || _content.World.Gella < fare)
        {
            _subsystemStatus = $"Not enough Gella for {dest.Name} (need {fare}G).";
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            RefreshSubsystemOverlay();
            return false;
        }
        // SCUS_972.03 0x29E9C8/0x29E9E8/0x29EB18: V[2] = dest station, V[3] = fare, V[9] = 99.
        // Stage 11 (0x98ACF) deducts GELLA -= V[3] and warps when invoked by script.
        WriteScriptRegister(2, _subsystemSelection);
        WriteScriptRegister(3, fare);
        WriteScriptRegister(9, 99);
        _content.World.CurrentTrainStation = _subsystemSelection;
        if (!_subsystemOpenedByScript) _content.World.Gella -= fare;
        _subsystemCommitted = true;
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        CloseRetailSubsystem(cancelled: false);
        return true;
    }

    private string FormatExExtraLabel(Wild3ExUnlock extra) => Wild3World.FormatExExtraLabel(extra, _content.Executable);

    private bool ConfirmExFileUnlock()
    {
        if (_subsystemSelection < 0 || _subsystemSelection >= ExFileUnlockOrder.Length) return false;
        Wild3ExUnlock extra = ExFileUnlockOrder[_subsystemSelection];
        string label = FormatExExtraLabel(extra);
        if (_content.World.UnlockedExExtras.HasFlag(extra))
        {
            switch (extra)
            {
                case Wild3ExUnlock.SoundTest:
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    OpenRetailSubsystem(4, fromScript: _subsystemOpenedByScript);
                    return true;
                case Wild3ExUnlock.Costumes:
                    _content.World.ToggleAlternateCostumes();
                    SyncFieldAvatarAppearance();
                    _subsystemStatus = $"{label}: {(_content.World.AlternateCostumesActive ? "ON" : "OFF")}!";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshSubsystemOverlay();
                    return true;
                case Wild3ExUnlock.EventTheater:
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    CloseRetailSubsystem(cancelled: false);
                    PlayIntermissionMovie(_intermissionGalleryIndex++ % 4);
                    return true;
                case Wild3ExUnlock.NewGamePlus:
                    if (_content.World.StoryBeat == Wild3StoryBeat.GameCleared)
                    {
                        _content.World.StartNewGamePlus();
                        _subsystemStatus = $"{label} started! Party Level, Gella, EX Keys & Bestiary carried over.";
                        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                        RefreshSubsystemOverlay();
                        return true;
                    }
                    _subsystemStatus = $"{label} requires Game Cleared status.";
                    PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
                    RefreshSubsystemOverlay();
                    return false;
                default:
                    _subsystemStatus = $"{label} is unlocked.";
                    PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
                    RefreshSubsystemOverlay();
                    return true;
            }
        }
        int keyCost = Wild3World.RetailExFileKeyCost(extra);
        bool ok = _content.World.TryUnlockRetailExExtra(extra);
        _subsystemStatus = ok
            ? $"Unlocked EX File extra: {label} (-{keyCost} EX {(keyCost == 1 ? "Key" : "Keys")})!"
            : $"Need {keyCost} EX File {(keyCost == 1 ? "Key" : "Keys")} to unlock {label} (have {_content.World.TotalExFileKeys}).";
        PlayRetailUiSfx(ok ? Wild3Executable.ItemGetSfxId : Wild3Executable.UiErrorSfxId);
        RefreshSubsystemOverlay();
        return ok;
    }

    private string RetailGardenCropName(int cropIndex)
    {
        Wild3GardenCropState crop = _content.World.GetRetailGardenCrop(cropIndex);
        if (_content.Catalog is { } cat && crop.ItemId >= 0 && crop.ItemId < cat.ItemNames.Count && cat.ItemNames[crop.ItemId].Length > 0)
            return cat.ItemNames[crop.ItemId];
        return cropIndex switch
        {
            0 => "Heal Berry",
            1 => "Potion Berry",
            2 => "Mega Berry",
            3 => "Revive Fruit",
            4 => "Holy Root",
            5 => "Tiny Flower",
            6 => "Mini Carrot",
            7 => "Full Carrot",
            _ => $"Crop #{cropIndex}",
        };
    }

    private string VitalizeMediumName(int mediumIndex)
    {
        if (_content.Catalog is { } cat && mediumIndex >= 0 && mediumIndex < cat.MediumNames.Count && cat.MediumNames[mediumIndex].Length > 0)
            return cat.MediumNames[mediumIndex];
        return mediumIndex >= 0 && mediumIndex < DefaultVitalizeMediumNames.Length
            ? DefaultVitalizeMediumNames[mediumIndex]
            : $"Medium #{mediumIndex + 1}";
    }

    private void RefreshSubsystemOverlay()
    {
        if (_subsystemLabel is null || !SubsystemOverlayOpen) return;
        if (_subsystemTabLabel is not null) _subsystemTabLabel.Text = _activeSubsystemId switch
        {
            1 => RetailGardenLabel(11, "Gardening"),
            2 => _subsystemMode == 0 ? "Save Data" : "Load Data",
            4 => "Music Box",
            5 => "ARM Meister",
            6 => _subsystemMode == 0 ? RetailSandcraftDockLabel(0, "Parts Research")
                : (_subsystemMode == 2 ? (_content.Executable is { ShopAndServiceLabels.Count: > 1 } && _content.Executable.ShopAndServiceLabels[1].Length > 0 ? _content.Executable.ShopAndServiceLabels[1] : "Sell")
                : (_content.Executable is { ShopAndServiceLabels.Count: > 18 } ? _content.Executable.ShopAndServiceLabels[18] : "Setting")),
            7 => RetailMgtLabel(0, "Select Medium"),
            8 => "Gunner's Heaven",
            9 => "Train Network",
            10 => _content.Executable is { ExFileLabels.Count: > 0 } ? _content.Executable.ExFileLabels[0] : "EX File",
            _ => "System",
        };
        var lines = new List<string>(24);
        switch (_activeSubsystemId)
        {
            case 1:
                lines.Add($"=== SECRET GARDEN (8 BEDS / 8 CROPS) ===   Harvest Stock: {_content.World.TotalRetailGardenHarvestStock}");
                Wild3GardenCropState selCrop = _content.World.GetRetailGardenCrop(_subsystemCropSelection);
                lines.Add($"Selected Seed (< / >): {RetailGardenCropName(_subsystemCropSelection)}  Held: {_content.World.GetItemCount(selCrop.ItemId)}  Rate: {selCrop.HarvestChancePct}%  Ready: {selCrop.HarvestStock}");
                lines.Add("");
                for (int p = 0; p < Wild3World.RetailGardenPlotCount; p++)
                {
                    Wild3GardenPlotState plot = _content.World.GetRetailGardenPlot(p);
                    string mark = p == _subsystemSelection ? ">" : " ";
                    if (plot.CropIndex < 0)
                    {
                        lines.Add($"{mark} Bed {p + 1}: [Empty]");
                    }
                    else
                    {
                        int stage = _content.World.GetRetailGardenPlotStage(p, _content.Executable);
                        Wild3GardenCropState crop = _content.World.GetRetailGardenCrop(plot.CropIndex);
                        lines.Add($"{mark} Bed {p + 1}: {RetailGardenCropName(plot.CropIndex),-14}  Progress {plot.Progress}/{crop.BattlesToMature}  Stage {stage}/4");
                    }
                }
                lines.Add("");
                lines.Add($"[Up/Dn] Bed  [Lt/Rt] Seed  [O] {RetailGardenLabel(12, "Sow")}  [Sq] {RetailGardenLabel(14, "Harvest")}  [L1] {RetailGardenLabel(13, "Breeding")}  [R1] Grow  [Tri] Exit");
                break;

            case 2:
            {
                string modeTag = _subsystemMode == 0 ? RetailMemCardLabel(0, "Save") : RetailMemCardLabel(1, "Load");
                string mgrTitle = RetailMemCardLabel(3, "Save Data Management");
                lines.Add($"=== {mgrTitle.ToUpperInvariant()} ({modeTag}) ===   Slot {_subsystemSelection + 1}/{RetailContent.SaveSlotCount}");
                lines.Add("");
                int firstSlot = Math.Clamp(_subsystemSelection - 3, 0, Math.Max(0, RetailContent.SaveSlotCount - 8));
                int endSlot = Math.Min(RetailContent.SaveSlotCount, firstSlot + 8);
                for (int sl = firstSlot; sl < endSlot; sl++)
                {
                    string mark = sl == _subsystemSelection ? ">" : " ";
                    if (_content.ReadSaveSlotSummary(sl) is { } sum)
                    {
                        string chTag = sum.Chapter == 0 ? "Prol" : $"Ch.{sum.Chapter}";
                        string locTitle = "Filgaia";
                        if (_content.Interpreter is { Stages: { } stList } && sum.StageModule >= 0 && sum.StageModule < stList.Count
                            && _content.StageTitles is { } sTitles
                            && sTitles.TryGet(Wild3StageTitle.IdOf(stList[sum.StageModule].Name), out string stTitle)
                            && stTitle.Length > 0)
                            locTitle = stTitle;
                        lines.Add($"{mark} Slot {sl + 1:D2}: {sum.LeaderName,-10} Lv{sum.LeaderLevel,2}  {chTag,-4}  {sum.Gella,7}G  {locTitle,-18} {TimeSpan.FromSeconds(sum.PlayTimeSeconds).ToString(@"hh\:mm\:ss")}");
                    }
                    else
                        lines.Add($"{mark} Slot {sl + 1:D2}: [Empty]");
                }
                lines.Add("");
                lines.Add(RetailMemCardManageLabel(0, "Please select a process."));
                lines.Add($"[Up/Dn] Slot  [Lt/Rt/Sq] {RetailMemCardLabel(0, "Save")}/{RetailMemCardLabel(1, "Load")}  [O] Confirm  [L1] {RetailMemCardManageLabel(1, "Copy")}  [R1] {RetailMemCardManageLabel(2, "Delete")}  [Tri] Exit");
                break;
            }

            case 5:
            {
                int slot = Math.Clamp(_subsystemMode, 0, Math.Max(0, _content.World.Party.Count - 1));
                Wild3PartyMember? m = slot < _content.World.Party.Count ? _content.World.Party[slot] : null;
                lines.Add($"=== ARM MEISTER TUNE-UP ===   Gella: {_content.World.Gella}G");
                if (m is not null)
                {
                    lines.Add($"Drifter (< / >): {m.Name}   ARM Modifications: {m.ArmUpgradeLevel}/15   Power:{m.ArmPower} Aim:{m.ArmAim} Bullets:{m.MaxBullets}");
                    lines.Add("");
                    var tbl = _content.Executable?.ArmTuneUpTable;
                    int dIdx = tbl is not null && m.Drifter >= 0 && m.Drifter < tbl.Count ? m.Drifter : slot;
                    bool hasDiscount = _content.World.GetItemCount(154) > 0;
                    for (int i = 0; i < ArmMeisterStats.Length; i++)
                    {
                        Wild3ArmStat st = ArmMeisterStats[i];
                        string mark = i == _subsystemSelection ? ">" : " ";
                        int curLv = st switch
                        {
                            Wild3ArmStat.Shot => m.ShotLevel,
                            Wild3ArmStat.Hit => m.HitLevel,
                            Wild3ArmStat.Bullets => m.BulletLevel,
                            Wild3ArmStat.Critical => m.CritLevel,
                            Wild3ArmStat.Weight => m.WeightLevel,
                            _ => 0,
                        };
                        string costStr = curLv >= 15 || m.ArmUpgradeLevel >= 15 ? "[MAX]" : "";
                        if (costStr.Length == 0 && tbl is not null && dIdx < tbl.Count && curLv + 1 < tbl[dIdx].Count)
                        {
                            Wild3ArmTuneUpEntry nx = tbl[dIdx][curLv + 1];
                            ushort raw = st switch
                            {
                                Wild3ArmStat.Shot => nx.ShotCost,
                                Wild3ArmStat.Hit => nx.HitCost,
                                Wild3ArmStat.Bullets => nx.BulletsCost,
                                Wild3ArmStat.Critical => nx.CriticalCost,
                                Wild3ArmStat.Weight => nx.WeightCost,
                                _ => (ushort)0,
                            };
                            costStr = $"Next: {Wild3Executable.RetailArmUpgradeCost(raw, hasDiscount),6}G";
                        }
                        lines.Add($"{mark} {st,-10} Lv {curLv,2}/15   {costStr}");
                    }
                }
                lines.Add("");
                string upgLbl = _content.Executable is { ShopAndServiceLabels.Count: > 10 } ? _content.Executable.ShopAndServiceLabels[8] : "Upgrade";
                string initLbl = _content.Executable is { ShopAndServiceLabels.Count: > 10 } ? _content.Executable.ShopAndServiceLabels[9] : "Initialize Upgrade";
                lines.Add($"[Up/Dn] Stat  [Lt/Rt] Drifter  [O] {upgLbl}  [Sq] {initLbl}  [Tri] Exit");
                break;
            }

            case 4:
                lines.Add($"=== ROLLING STONE MUSIC BOX ===   Mode (< / >): {MusicBoxPlayModeLabel(_subsystemMode)}   Track {_subsystemSelection:D2}/{Wild3BgmArchive.TrackCount - 1:D2}");
                lines.Add("");
                int mStart = Math.Max(0, _subsystemSelection - 5);
                int mEnd = Math.Min(Wild3BgmArchive.TrackCount, mStart + 12);
                for (int t = mStart; t < mEnd; t++)
                {
                    string mark = t == _subsystemSelection ? ">" : " ";
                    string retailLabel = _content.Bgm?.MusicBoxLabel(t) ?? $"TRACK_{t:D3}";
                    string heard = _content.World.IsMusicBoxTrackUnlocked(t) ? "*" : " ";
                    string dur = TimeSpan.FromSeconds(_content.GetBgmTrackDuration(t)).ToString(@"mm\:ss");
                    lines.Add($"{mark}{heard} #{t:D3}  {retailLabel,-12}  ({dur})");
                }
                lines.Add("");
                lines.Add("[Up/Dn] Track  [Lt/Rt] Mode  [O] Play  [Sq] Stop  [Tri] Exit");
                break;

            case 6:
            {
                string researchLbl = RetailSandcraftDockLabel(0, "Parts Research");
                string repairLbl = RetailSandcraftDockLabel(2, "Repair Ship");
                string settingLbl = _content.Executable is { ShopAndServiceLabels.Count: > 20 } ? _content.Executable.ShopAndServiceLabels[18] : "Setting";
                string equipLbl = _content.Executable is { ShopAndServiceLabels.Count: > 20 } ? _content.Executable.ShopAndServiceLabels[19] : "Change Equipment";
                string crewLbl = _content.Executable is { ShopAndServiceLabels.Count: > 20 } ? _content.Executable.ShopAndServiceLabels[20] : "Select Crew";
                string reqLbl = RetailSandcraftDockLabel(7, "Required");
                string devLbl = RetailSandcraftDockLabel(8, "Developed");
                string sellLbl = _content.Executable is { ShopAndServiceLabels.Count: > 1 } && _content.Executable.ShopAndServiceLabels[1].Length > 0 ? _content.Executable.ShopAndServiceLabels[1] : "Sell";
                string modeLabel = _subsystemMode == 0 ? researchLbl.ToUpperInvariant() : (_subsystemMode == 2 ? sellLbl.ToUpperInvariant() : $"{settingLbl.ToUpperInvariant()} ({equipLbl})");
                int fossils = _content.World.GetItemCount(Wild3ItemIds.DragonFossil);
                if (_content.Executable is { } scExe) _content.World.SyncVehicleMaxHp(scExe);
                int curHp = _content.World.SandcraftHp;
                int maxHp = _content.World.SandcraftMaxHp;
                int hullPct = maxHp > 0 ? Math.Clamp(curHp * 100 / maxHp, 0, 100) : 100;
                lines.Add($"=== SANDCRAFT: {modeLabel} ===   Fossils: {fossils}   Gella: {_content.World.Gella}G   Hull: {curHp}/{maxHp} ({hullPct}%)");
                if (_content.Executable is { } exe)
                {
                    var (weight, engOut, overweight) = _content.World.ComputeSandcraftLoad(exe);
                    lines.Add($"Load: {weight}/{engOut}{(overweight ? " [OVERWEIGHT]" : "")}   SHT:{_content.World.SandcraftCannonSht} HIT:{_content.World.SandcraftCannonHit} DEF:{_content.World.SandcraftFrameDef} MGR:{_content.World.SandcraftFrameMgr}");
                    lines.Add("");
                    int sStart = Math.Max(0, _subsystemSelection - 5);
                    int sEnd = Math.Min(exe.SandcraftParts.Count, sStart + 10);
                    for (int i = sStart; i < sEnd; i++)
                    {
                        Wild3SandcraftPartRecord p = exe.SandcraftParts[i];
                        string mark = i == _subsystemSelection ? ">" : " ";
                        int owned = _content.World.GetSandcraftPartCount(p.Id);
                        bool eq = _content.World.GetEquippedSandcraftPart(p.Category) == p.Id;
                        bool activeShell = p.Category == Wild3SandcraftCategory.ElementalShell && owned > 0 && p.Id - 32 == _content.World.SelectedSandcraftShellIndex;
                        string tag = eq ? "[EQ]" : (activeShell ? $"*x{owned}" : (owned > 0 ? (p.Id < 32 ? $"[{devLbl}]" : $"x{owned}") : " -- "));
                        string priceCol = _subsystemMode == 2 ? $"Sell:{p.DragonFossilCost / 2,2}G" : $"{reqLbl}:{p.DragonFossilCost,2}F";
                        lines.Add($"{mark} {p.Name,-22} {p.Category,-10} {tag,-11} {priceCol}  WGT:{p.Weight,3}  OUT:{p.EngineOutput,3}");
                    }
                    if (_subsystemSelection >= 0 && _subsystemSelection < exe.SandcraftParts.Count)
                        lines.Add($"Info: {exe.SandcraftParts[_subsystemSelection].Description}");
                }
                lines.Add($"[Up/Dn] Part  [Lt/Rt/Sq] Mode  [O] Develop/Equip/Sell  [L1] {repairLbl}  [R1] {crewLbl}  [Tri] Exit");
                break;
            }

            case 7:
                lines.Add($"=== GUARDIAN LORD: SELECT MEDIUM ===   Golden: {_content.World.GoldenMediumTotalCount}/{Wild3World.GoldenMediumCount}");
                lines.Add("Choose two Mediums to awaken to GOLD (+13 stat bonus tier).");
                lines.Add("");
                for (int i = 0; i < Wild3World.GoldenMediumCount; i++)
                {
                    string mark = i == _subsystemSelection ? ">" : " ";
                    bool gold = _content.World.IsMediumGolden(i);
                    string state = gold ? "[GOLD]" : (i == _subsystemVitalizeFirst ? "[PICK 1]" : "[Ready]");
                    lines.Add($"{mark} {VitalizeMediumName(i),-16} {state}");
                }
                lines.Add("");
                lines.Add($"[Up/Dn] Medium  [O] {RetailMgtLabel(1, "Select")} / {RetailMgtLabel(2, "Confirm")}  [Sq] Clear  [Tri] Exit");
                break;

            case 8:
            {
                IReadOnlyList<Wild3GunnerLeague> leagues = _content.World.GetGunnerLeagues();
                lines.Add($"=== GUNNER'S HEAVEN ARENA ===   Gella: {_content.World.Gella}G");
                lines.Add("Select a division to enter:");
                lines.Add("");
                for (int i = 0; i < leagues.Count; i++)
                {
                    Wild3GunnerLeague lg = leagues[i];
                    string mark = i == _subsystemSelection ? ">" : " ";
                    string avail = !lg.Unlocked ? "[LOCKED]" : (lg.CanAfford ? "[OPEN]" : "[LOW GELLA]");
                    string lgName = RetailMgtLabel(4 + i, lg.Name);
                    lines.Add($"{mark} {lgName,-20} {RetailMgtLabel(8, "Fee")}: {lg.Fee,5}G   {avail}");
                }
                lines.Add("");
                lines.Add($"[Up/Dn] League  [O] {RetailMgtLabel(3, "Entry")}  [Tri] Cancel");
                break;
            }

            case 9:
                lines.Add($"=== FILGAIA TRAIN NETWORK ===   Gella: {_content.World.Gella}G");
                if (_content.Executable is { } trExe)
                {
                    string hereName = _subsystemTrainOrigin >= 0 && _subsystemTrainOrigin < trExe.TrainStations.Count
                        ? trExe.TrainStations[_subsystemTrainOrigin].Name
                        : $"Station #{_subsystemTrainOrigin}";
                    string hereLbl = RetailMgtLabel(7, "Here");
                    string feeLbl = RetailMgtLabel(8, "Fee");
                    lines.Add($"{hereLbl}: {hereName}");
                    lines.Add("");
                    bool hasDiscount = _content.World.GetItemCount(154) > 0;
                    int limit = Math.Min(5, trExe.TrainStations.Count);
                    for (int i = 0; i < limit; i++)
                    {
                        Wild3TrainStationRecord st = trExe.TrainStations[i];
                        string mark = i == _subsystemSelection ? ">" : " ";
                        if (i == _subsystemTrainOrigin)
                        {
                            lines.Add($"{mark} {st.Name,-26} [{hereLbl}]");
                        }
                        else
                        {
                            bool unlocked = _content.World.IsTrainStationUnlocked(trExe, i);
                            int fare = trExe.TrainFare(_subsystemTrainOrigin, i, hasDiscount);
                            string status = !unlocked ? "[LOCKED]" : (_content.World.Gella >= fare ? $"{feeLbl}: {fare,4}G" : $"{feeLbl}: {fare,4}G (Need Gella)");
                            lines.Add($"{mark} {st.Name,-26} {status}");
                        }
                    }
                }
                lines.Add("");
                lines.Add("[Up/Dn] Station  [O] Board Train  [Tri] Cancel");
                break;

            case 10:
            {
                string exTitle = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[0] : "EX File";
                string svLbl = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[3] : "Number of saves: ";
                string ctLbl = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[4] : "Number of continues: ";
                string goLbl = _content.Executable is { ExFileLabels.Count: > 5 } ? _content.Executable.ExFileLabels[5] : "Number of game overs: ";
                lines.Add($"=== {exTitle.ToUpperInvariant()} ===   EX File Keys: {_content.World.TotalExFileKeys}   Unlocked: {_content.World.UnlockedExCount}/8");
                lines.Add($"Gella: {_content.World.Gella}G   Migrant Level: {_content.World.EffectiveMigrantLevel}/{Wild3World.MaxMigrantLevel}   Chests: {_content.World.OpenedChestCount}/318   Puzzles: {_content.World.SolvedPuzzleCount}/20");
                lines.Add($"{svLbl}{_content.World.SaveCount}   {ctLbl}{_content.World.ContinueCount}   {goLbl}{_content.World.GameOverCount}");
                lines.Add($"Bestiary: {_content.World.DefeatedMonsterCount}/{Wild3MonsterArchive.EntryCount}   Abyss Floor: {_content.World.AbyssFloorsCleared}/100");
                lines.Add("");
                for (int i = 0; i < ExFileUnlockOrder.Length; i++)
                {
                    Wild3ExUnlock extra = ExFileUnlockOrder[i];
                    string mark = i == _subsystemSelection ? ">" : " ";
                    bool open = _content.World.UnlockedExExtras.HasFlag(extra);
                    string exLabel = FormatExExtraLabel(extra);
                    int exCost = Wild3World.RetailExFileKeyCost(extra);
                    string state = !open
                        ? $"[{exCost} EX {(exCost == 1 ? "Key" : "Keys")}]"
                        : (extra == Wild3ExUnlock.Costumes ? $"[ON/OFF: {(_content.World.AlternateCostumesActive ? "ON" : "OFF")}]" : "[OPEN]");
                    lines.Add($"{mark} {exLabel,-24} {state}");
                }
                lines.Add("");
                lines.Add("[Up/Dn] Extra  [O] Unlock / Activate  [Tri] Exit");
                break;
            }
        }
        if (!string.IsNullOrEmpty(_subsystemStatus))
        {
            lines.Add("");
            lines.Add(_subsystemStatus);
        }
        _subsystemLabel.Text = string.Join('\n', lines);
    }
}
