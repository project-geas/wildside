// SPDX-License-Identifier: AGPL-3.0-only
using System;
using Godot;
using Wol.Engine.Audio;
using Wol.Engine.Controls;
using Wol.Engine.Display;
using Wol.Games.Wild3;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Title;

/// <summary>
/// The settings window the title's Settings item opens: the shared graphics panel, the shared controls panel for
/// the pad's buttons, and the Wild Arms 3 Audio & Gameplay tab. Graphics are saved when it closes, controls as they change.
/// </summary>
public sealed partial class SettingsDialog : AcceptDialog
{
    private DisplaySettings _display = null!;
    private GraphicsSettings _graphics = null!;
    private RetailContent? _content;
    private AudioDirector? _audio;
    private TabContainer _tabs = null!;

    /// <summary>Most recent retail <c>SCUS_972.03 SYS[12]</c> UI SFX ID played by the settings window (<c>0x8001..0x8005</c>).</summary>
    public int LastSettingsUiSfxId { get; private set; } = -1;

    private void PlaySettingsUiSfx(int retailSfxId)
    {
        LastSettingsUiSfxId = retailSfxId;
        if (_content is null || _audio is null) return;
        if (_content.ResolveRetailSfxClip(retailSfxId) is { } clip)
            _audio.PlaySound(clip, volume: _content.EffectiveSfxVolumeLinear);
    }
    private HSlider? _bgmSlider;
    private Label? _bgmValueLabel;
    private HSlider? _sfxSlider;
    private Label? _sfxValueLabel;
    private CheckButton? _muteToggle;
    private OptionButton? _battleSpeedOption;
    private CheckButton? _autoReloadToggle;
    private CheckButton? _soundMonoToggle;
    private CheckButton? _compassOffToggle;
    private CheckButton? _battleCommandFixedToggle;
    private CheckButton? _cursorMemoryToggle;
    private CheckButton? _screenSaverOffToggle;
    private CheckButton? _controllerCustomizeToggle;
    private CheckButton? _screenCustomizeToggle;
    private CheckButton? _manualActionOrderToggle;
    private HSlider? _screenOffsetXSlider;
    private Label? _screenOffsetXLabel;
    private HSlider? _screenOffsetYSlider;
    private Label? _screenOffsetYLabel;

    public override void _Ready()
    {
        _display = GetNode<DisplaySettings>("/root/DisplaySettings");
        _content = GetNodeOrNull<RetailContent>("/root/RetailContent");
        _audio = GetNodeOrNull<AudioDirector>("/root/AudioDirector");
        Title = "Setting";
        OkButtonText = "Close";
        Exclusive = true;
        _tabs = new TabContainer { Name = "Tabs", CustomMinimumSize = new Vector2(780, 560) };
        _tabs.TabSelected += _ => PlaySettingsUiSfx(Wild3Executable.UiCursorSfxId);
        AddChild(_tabs);

        var scroll = new ScrollContainer { Name = "General", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(scroll);
        var options = new VBoxContainer { Name = "Options", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        options.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(options);
        options.AddChild(new Label { Text = "Display and graphics" });
        // The shared engine panel; the console draws a frame every two vertical blanks, 30 a second.
        _graphics = GD.Load<PackedScene>("res://addons/wol_engine/runtime/display/graphics_settings.tscn").Instantiate<GraphicsSettings>();
        _graphics.Name = "Graphics";
        _graphics.OriginalFrameRate = 30;
        options.AddChild(_graphics);
        options.AddChild(new Label
        {
            Text = "Fullscreen uses the display's native resolution. The title keeps its 4:3.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });

        var controlsScroll = new ScrollContainer { Name = "Controls", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(controlsScroll);
        controlsScroll.AddChild(new ControlsSettings
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Name = "Controls",
            Actions = new[] { "ps_up", "ps_down", "ps_left", "ps_right", "ps_circle", "ps_cross", "ps_triangle", "ps_square", "ps_l1", "ps_r1", "ps_l2", "ps_r2", "ps_r3", "ps_start", "ps_select" },
            Labels = new[] { "Up", "Down", "Left", "Right", "○ Circle", "× Cross", "△ Triangle", "□ Square", "L1", "R1", "L2", "R2", "R3", "Start", "Select" },
        });

        // Wild Arms 3 Audio & Gameplay tab (binds directly to RetailContent & Wild3World).
        var audioScroll = new ScrollContainer { Name = "Audio & Gameplay", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _tabs.AddChild(audioScroll);
        var audioBox = new VBoxContainer { Name = "AudioGameplayOptions", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        audioBox.AddThemeConstantOverride("separation", 12);
        audioScroll.AddChild(audioBox);

        audioBox.AddChild(new Label { Text = "Audio Mixer (SPU-ADPCM BGM & Sound Effects)" });
        (_bgmSlider, _bgmValueLabel) = AddVolumeRow(audioBox, "BGM Volume:", v => { if (_content is not null) _content.BgmVolumeDb = v; });
        (_sfxSlider, _sfxValueLabel) = AddVolumeRow(audioBox, "SFX Volume:", v => { if (_content is not null) _content.SfxVolumeDb = v; });

        _muteToggle = new CheckButton { Text = "Mute All Audio (BGM & SFX)" };
        _muteToggle.Toggled += pressed =>
        {
            if (_content is not null) _content.AudioMuted = pressed;
            if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
            PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId);
        };
        audioBox.AddChild(_muteToggle);

        audioBox.AddChild(new HSeparator());
        audioBox.AddChild(new Label { Text = "Wild Arms 3 Gameplay Preferences" });

        var speedRow = new HBoxContainer();
        speedRow.AddChild(new Label { Text = "Battle Speed:", CustomMinimumSize = new Vector2(180, 0) });
        _battleSpeedOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _battleSpeedOption.AddItem("1 - Slow (Cinematic)", 1);
        _battleSpeedOption.AddItem("2 - Normal (Retail Default)", 2);
        _battleSpeedOption.AddItem("3 - Fast (Snappy Turns)", 3);
        _battleSpeedOption.ItemSelected += idx =>
        {
            if (_content is not null) _content.World.BattleSpeed = Math.Clamp((int)idx + 1, 1, 3);
            PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId);
        };
        speedRow.AddChild(_battleSpeedOption);
        audioBox.AddChild(speedRow);

        _autoReloadToggle = new CheckButton { Text = "ARM Auto-Reload on Empty Chamber" };
        _autoReloadToggle.Toggled += pressed =>
        {
            if (_content is not null) _content.World.AutoReload = pressed;
            PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId);
        };
        audioBox.AddChild(_autoReloadToggle);

        audioBox.AddChild(new HSeparator());
        audioBox.AddChild(new Label { Text = "Retail System Window Options" });

        _soundMonoToggle = new CheckButton { Name = "SoundMonoToggle", Text = "Sound Output: Mono (Off = Stereo)" };
        _soundMonoToggle.Toggled += pressed => { if (_content is not null) _content.World.SoundMono = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_soundMonoToggle);

        _compassOffToggle = new CheckButton { Name = "CompassOffToggle", Text = "Hide Field Compass HUD (Compass OFF)" };
        _compassOffToggle.Toggled += pressed => { if (_content is not null) _content.World.CompassOff = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_compassOffToggle);

        _battleCommandFixedToggle = new CheckButton { Name = "BattleCommandFixedToggle", Text = "Battle Command Cross: Fixed (Direct Cardinal Jump)" };
        _battleCommandFixedToggle.Toggled += pressed => { if (_content is not null) _content.World.BattleCommandFixed = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_battleCommandFixedToggle);

        _cursorMemoryToggle = new CheckButton { Name = "CursorMemoryToggle", Text = "Battle Cursor Memory (Remember Last Command)" };
        _cursorMemoryToggle.Toggled += pressed => { if (_content is not null) _content.World.CursorMemory = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_cursorMemoryToggle);

        _screenSaverOffToggle = new CheckButton { Name = "ScreenSaverOffToggle", Text = "Disable 300s Idle Screen Saver" };
        _screenSaverOffToggle.Toggled += pressed => { if (_content is not null) _content.World.ScreenSaverOff = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_screenSaverOffToggle);

        _controllerCustomizeToggle = new CheckButton { Name = "ControllerCustomizeToggle", Text = "Controller: Customize (Off = Normal)" };
        _controllerCustomizeToggle.Toggled += pressed => { if (_content is not null) _content.World.ControllerCustomize = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_controllerCustomizeToggle);

        _screenCustomizeToggle = new CheckButton { Name = "ScreenCustomizeToggle", Text = "Adjust Screen: Customize (Off = Normal)" };
        _screenCustomizeToggle.Toggled += pressed => { if (_content is not null) _content.World.ScreenCustomize = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_screenCustomizeToggle);

        (_screenOffsetXSlider, _screenOffsetXLabel) = AddOffsetRow(audioBox, "ScreenOffsetXSlider", "Screen X Offset (px):", v =>
        {
            if (_content is not null) { _content.World.ScreenOffsetX = v; _content.World.ScreenCustomize = _content.World.ScreenOffsetX != 0 || _content.World.ScreenOffsetY != 0; _screenCustomizeToggle?.SetPressedNoSignal(_content.World.ScreenCustomize); }
        });
        (_screenOffsetYSlider, _screenOffsetYLabel) = AddOffsetRow(audioBox, "ScreenOffsetYSlider", "Screen Y Offset (px):", v =>
        {
            if (_content is not null) { _content.World.ScreenOffsetY = v; _content.World.ScreenCustomize = _content.World.ScreenOffsetX != 0 || _content.World.ScreenOffsetY != 0; _screenCustomizeToggle?.SetPressedNoSignal(_content.World.ScreenCustomize); }
        });

        _manualActionOrderToggle = new CheckButton { Name = "ManualActionOrderToggle", Text = "Formation Action Turn: Manual (Off = RFX Order)" };
        _manualActionOrderToggle.Toggled += pressed => { if (_content is not null) _content.World.BattleManualActionOrder = pressed; PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId); };
        audioBox.AddChild(_manualActionOrderToggle);

        var resetBtn = new Button { Text = "Reset Audio & Gameplay Defaults", SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        resetBtn.Pressed += ResetAudioGameplayDefaults;
        audioBox.AddChild(resetBtn);

        audioBox.AddChild(new Label
        {
            Text = "All 126 BGM tracks decode directly from the installed BGM/WA3BGM.DAT archive at full retail loop length.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });

        VisibilityChanged += () =>
        {
            if (!Visible)
            {
                _display.SavePreferences();
                PlaySettingsUiSfx(Wild3Executable.UiCancelSfxId);
            }
        };
    }

    /// <summary>Restores retail Audio &amp; Gameplay defaults (BGM -6 dB, SFX -4 dB, unmuted, Battle Speed 2, Auto-Reload off).</summary>
    public void ResetAudioGameplayDefaults()
    {
        if (_content is null) return;
        _content.BgmVolumeDb = -6f;
        _content.SfxVolumeDb = -4f;
        _content.AudioMuted = false;
        _content.World.BattleSpeed = 2;
        _content.World.AutoReload = false;
        _content.World.SoundMono = false;
        _content.World.CompassOff = false;
        _content.World.BattleCommandFixed = false;
        _content.World.CursorMemory = false;
        _content.World.ScreenSaverOff = false;
        _content.World.ControllerCustomize = false;
        _content.World.ScreenCustomize = false;
        _content.World.BattleManualActionOrder = false;
        _content.World.ResetManualActionOrder();
        _content.World.ResetControllerBindingsToDefault();
        _content.World.ResetScreenOffsetToDefault();
        if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
        RefreshAudioGameplay();
        PlaySettingsUiSfx(Wild3Executable.UiConfirmSfxId);
    }

    /// <summary>Selects a settings tab by index (0=General, 1=Controls, 2=Audio & Gameplay).</summary>
    public void SelectTab(int index)
    {
        if (_tabs is not null && index >= 0 && index < _tabs.GetTabCount())
        {
            _tabs.CurrentTab = index;
            PlaySettingsUiSfx(Wild3Executable.UiCursorSfxId);
        }
    }

    private void RefreshAudioGameplay()
    {
        if (_content is null) return;
        if (_bgmSlider is not null) _bgmSlider.SetValueNoSignal(_content.BgmVolumeDb);
        if (_bgmValueLabel is not null) _bgmValueLabel.Text = $"{_content.BgmVolumeDb:0} dB";
        if (_sfxSlider is not null) _sfxSlider.SetValueNoSignal(_content.SfxVolumeDb);
        if (_sfxValueLabel is not null) _sfxValueLabel.Text = $"{_content.SfxVolumeDb:0} dB";
        if (_muteToggle is not null) _muteToggle.SetPressedNoSignal(_content.AudioMuted);
        if (_battleSpeedOption is not null) _battleSpeedOption.Select(Math.Clamp(_content.World.BattleSpeed - 1, 0, 2));
        if (_autoReloadToggle is not null) _autoReloadToggle.SetPressedNoSignal(_content.World.AutoReload);
        if (_soundMonoToggle is not null) _soundMonoToggle.SetPressedNoSignal(_content.World.SoundMono);
        if (_compassOffToggle is not null) _compassOffToggle.SetPressedNoSignal(_content.World.CompassOff);
        if (_battleCommandFixedToggle is not null) _battleCommandFixedToggle.SetPressedNoSignal(_content.World.BattleCommandFixed);
        if (_cursorMemoryToggle is not null) _cursorMemoryToggle.SetPressedNoSignal(_content.World.CursorMemory);
        if (_screenSaverOffToggle is not null) _screenSaverOffToggle.SetPressedNoSignal(_content.World.ScreenSaverOff);
        if (_controllerCustomizeToggle is not null) _controllerCustomizeToggle.SetPressedNoSignal(_content.World.ControllerCustomize);
        if (_screenCustomizeToggle is not null) _screenCustomizeToggle.SetPressedNoSignal(_content.World.ScreenCustomize);
        if (_manualActionOrderToggle is not null) _manualActionOrderToggle.SetPressedNoSignal(_content.World.BattleManualActionOrder);
        if (_screenOffsetXSlider is not null) _screenOffsetXSlider.SetValueNoSignal(_content.World.ScreenOffsetX);
        if (_screenOffsetXLabel is not null) _screenOffsetXLabel.Text = $"{_content.World.ScreenOffsetX:+0;-0;0} px";
        if (_screenOffsetYSlider is not null) _screenOffsetYSlider.SetValueNoSignal(_content.World.ScreenOffsetY);
        if (_screenOffsetYLabel is not null) _screenOffsetYLabel.Text = $"{_content.World.ScreenOffsetY:+0;-0;0} px";
    }

    private static (HSlider Slider, Label ValueLabel) AddOffsetRow(VBoxContainer parent, string sliderName, string labelText, Action<int> onChanged)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = labelText, CustomMinimumSize = new Vector2(180, 0) });
        var slider = new HSlider { Name = sliderName, MinValue = -Wild3World.MaxScreenOffset, MaxValue = Wild3World.MaxScreenOffset, Step = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var valueLabel = new Label { CustomMinimumSize = new Vector2(72, 0), HorizontalAlignment = HorizontalAlignment.Right };
        slider.ValueChanged += value =>
        {
            int iv = (int)Math.Round(value);
            onChanged(iv);
            valueLabel.Text = $"{iv:+0;-0;0} px";
        };
        row.AddChild(slider);
        row.AddChild(valueLabel);
        parent.AddChild(row);
        return (slider, valueLabel);
    }

    /// <summary>Opens the window with the current values, the fullscreen choice focused.</summary>
    private (HSlider Slider, Label ValueLabel) AddVolumeRow(VBoxContainer parent, string labelText, Action<float> onChanged)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = labelText, CustomMinimumSize = new Vector2(180, 0) });
        var slider = new HSlider { MinValue = -30, MaxValue = 0, Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var valueLabel = new Label { CustomMinimumSize = new Vector2(72, 0), HorizontalAlignment = HorizontalAlignment.Right };
        slider.ValueChanged += value =>
        {
            onChanged((float)value);
            valueLabel.Text = $"{value:0} dB";
            if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
        };
        row.AddChild(slider);
        row.AddChild(valueLabel);
        parent.AddChild(row);
        return (slider, valueLabel);
    }

    public void Open()
    {
        _graphics.Refresh();
        RefreshAudioGameplay();
        PopupCentered();
        _tabs.CurrentTab = 0;
        PlaySettingsUiSfx(Wild3Executable.UiWindowOpenSfxId);
        GetNode<Control>("Tabs/General/Options/Graphics/Fullscreen").GrabFocus();
    }
}
