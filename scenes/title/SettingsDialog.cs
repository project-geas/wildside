// SPDX-License-Identifier: AGPL-3.0-only
using System;
using Godot;
using Wol.Engine.Controls;
using Wol.Engine.Display;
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
    private TabContainer _tabs = null!;
    private HSlider? _bgmSlider;
    private Label? _bgmValueLabel;
    private HSlider? _sfxSlider;
    private Label? _sfxValueLabel;
    private CheckButton? _muteToggle;
    private OptionButton? _battleSpeedOption;
    private CheckButton? _autoReloadToggle;

    public override void _Ready()
    {
        _display = GetNode<DisplaySettings>("/root/DisplaySettings");
        _content = GetNodeOrNull<RetailContent>("/root/RetailContent");
        Title = "Setting";
        OkButtonText = "Close";
        Exclusive = true;
        _tabs = new TabContainer { Name = "Tabs", CustomMinimumSize = new Vector2(780, 560) };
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
        var bgmRow = new HBoxContainer();
        bgmRow.AddChild(new Label { Text = "BGM Volume:", CustomMinimumSize = new Vector2(180, 0) });
        _bgmSlider = new HSlider { MinValue = -30, MaxValue = 0, Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _bgmValueLabel = new Label { CustomMinimumSize = new Vector2(72, 0), HorizontalAlignment = HorizontalAlignment.Right };
        _bgmSlider.ValueChanged += value =>
        {
            if (_content is not null) _content.BgmVolumeDb = (float)value;
            if (_bgmValueLabel is not null) _bgmValueLabel.Text = $"{value:0} dB";
            if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
        };
        bgmRow.AddChild(_bgmSlider);
        bgmRow.AddChild(_bgmValueLabel);
        audioBox.AddChild(bgmRow);

        var sfxRow = new HBoxContainer();
        sfxRow.AddChild(new Label { Text = "SFX Volume:", CustomMinimumSize = new Vector2(180, 0) });
        _sfxSlider = new HSlider { MinValue = -30, MaxValue = 0, Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _sfxValueLabel = new Label { CustomMinimumSize = new Vector2(72, 0), HorizontalAlignment = HorizontalAlignment.Right };
        _sfxSlider.ValueChanged += value =>
        {
            if (_content is not null) _content.SfxVolumeDb = (float)value;
            if (_sfxValueLabel is not null) _sfxValueLabel.Text = $"{value:0} dB";
            if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
        };
        sfxRow.AddChild(_sfxSlider);
        sfxRow.AddChild(_sfxValueLabel);
        audioBox.AddChild(sfxRow);

        _muteToggle = new CheckButton { Text = "Mute All Audio (BGM & SFX)" };
        _muteToggle.Toggled += pressed =>
        {
            if (_content is not null) _content.AudioMuted = pressed;
            if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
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
        };
        speedRow.AddChild(_battleSpeedOption);
        audioBox.AddChild(speedRow);

        _autoReloadToggle = new CheckButton { Text = "ARM Auto-Reload on Empty Chamber" };
        _autoReloadToggle.Toggled += pressed =>
        {
            if (_content is not null) _content.World.AutoReload = pressed;
        };
        audioBox.AddChild(_autoReloadToggle);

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
            if (!Visible) _display.SavePreferences();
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
        if (GetParent() is TitleSequence ts) ts.SyncAudioVolumes();
        RefreshAudioGameplay();
    }

    /// <summary>Selects a settings tab by index (0=General, 1=Controls, 2=Audio & Gameplay).</summary>
    public void SelectTab(int index)
    {
        if (_tabs is not null && index >= 0 && index < _tabs.GetTabCount())
            _tabs.CurrentTab = index;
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
    }

    /// <summary>Opens the window with the current values, the fullscreen choice focused.</summary>
    public void Open()
    {
        _graphics.Refresh();
        RefreshAudioGameplay();
        PopupCentered();
        _tabs.CurrentTab = 0;
        GetNode<Control>("Tabs/General/Options/Graphics/Fullscreen").GrabFocus();
    }
}
