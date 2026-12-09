// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Wol.Engine;
using Wol.Games.Wild3.Installation;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Startup;

/// <summary>
/// First run: the player installs from their own US Wild Arms 3 disc. Without a verified installation the game does
/// not start. <c>--install-disc=PATH</c> installs headlessly and exits.
/// </summary>
public partial class Startup : Control
{
    /// <summary>The title screen, once the installation is there.</summary>
    public const string TitleScene = "res://scenes/title/title.tscn";

    private RetailContent _content = null!;
    private Label _message = null!;
    private ProgressBar _progressBar = null!;
    private int _progressSteps;
    private LineEdit _path = null!;
    private Button _choose = null!, _install = null!;
    private FileDialog _picker = null!;
    private Task<string>? _worker;
    private string _captureInstallerPath = "";
    private int _captureDelayFrames;

    public override void _Ready()
    {
        _content = GetNode<RetailContent>("/root/RetailContent");
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (!argument.StartsWith("--install-disc=", StringComparison.Ordinal)) continue;
            string error;
            try
            {
                error = Install(argument["--install-disc=".Length..], message => GD.Print(message));
            }
            catch (Exception failure)
            {
                // A command-line install always ends, so an unexpected failure cannot leave it running.
                GD.PrintErr("INSTALL_FAILED: " + failure);
                GetTree().Quit(1);
                return;
            }
            if (error.Length != 0) GD.PrintErr("INSTALL_REJECTED: " + error);
            else GD.Print("INSTALL_OK: " + _content.GlobalRoot);
            GetTree().Quit(error.Length == 0 ? 0 : 1);
            return;
        }
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument.StartsWith("--capture-installer=", StringComparison.Ordinal))
                _captureInstallerPath = argument["--capture-installer=".Length..];
        }
        if (_content.Installed && _captureInstallerPath.Length == 0)
        {
            CallDeferred(MethodName.StartTitle);
            return;
        }
        BuildInstaller();
        if (_captureInstallerPath.Length > 0) _captureDelayFrames = 3;
    }

    private void StartTitle()
    {
        // Switching the console on plays the opening movie before the title, as the retail boot does.
        _content.BootMoviePending = true;
        _ = GetNode<SceneManager>("/root/SceneManager").ChangeScene(TitleScene);
    }

    private void BuildInstaller()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = new Color(0.03f, 0.04f, 0.09f), AnchorRight = 1, AnchorBottom = 1 });
        var centre = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(centre);
        var card = new PanelContainer { CustomMinimumSize = new Vector2(820, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.08f, 0.18f, 0.96f),
            BorderColor = new Color(0.92f, 0.78f, 0.36f, 0.95f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 30,
            ContentMarginTop = 26,
            ContentMarginRight = 30,
            ContentMarginBottom = 26,
        });
        centre.AddChild(card);

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 14);
        card.AddChild(column);

        var title = new Label
        {
            Text = "WILD ARMS 3",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1.0f, 0.88f, 0.40f),
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        column.AddChild(title);

        var subtitle = new Label
        {
            Text = "US Retail Disc Verification & Installer (SCUS-97203)",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.84f, 0.90f, 1.0f),
        };
        subtitle.AddThemeFontSizeOverride("font_size", 16);
        column.AddChild(subtitle);

        column.AddChild(new ColorRect
        {
            Color = new Color(0.92f, 0.78f, 0.36f, 0.80f),
            CustomMinimumSize = new Vector2(0f, 2f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        });

        var desc = new Label
        {
            Text = "This game runs only from your own copy of Wild Arms 3 (US, SCUS-97203).\n"
                + "Choose your disc image (ISO). All 42 retail files are verified byte-for-byte against "
                + "the retail digest catalog and copied unchanged. Nothing from the disc is bundled with this game.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.92f, 0.94f, 0.98f),
        };
        column.AddChild(desc);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        column.AddChild(row);
        _path = new LineEdit { PlaceholderText = "Select your Wild Arms 3 US disc image (*.iso)", SizeFlagsHorizontal = SizeFlags.ExpandFill, Editable = false };
        row.AddChild(_path);
        _choose = new Button { Text = "Choose disc...", CustomMinimumSize = new Vector2(150, 38) };
        row.AddChild(_choose);

        _install = new Button { Text = "Verify & Install from Disc", Disabled = true, CustomMinimumSize = new Vector2(0, 42) };
        column.AddChild(_install);

        _progressBar = new ProgressBar { MinValue = 0, MaxValue = 42, Value = 0, CustomMinimumSize = new Vector2(0, 18), ShowPercentage = false };
        _progressBar.AddThemeStyleboxOverride("background", new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.04f, 0.10f, 0.95f),
            BorderColor = new Color(0.75f, 0.64f, 0.30f, 0.85f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
        });
        _progressBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.95f, 0.78f, 0.24f) });
        column.AddChild(_progressBar);

        _message = new Label
        {
            Text = _content.Failure.Length > 0 ? _content.Failure : "Ready - select your US Wild Arms 3 ISO to begin.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.95f, 0.90f, 0.68f),
        };
        column.AddChild(_message);
        _picker = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = new[] { "*.iso ; Disc image" },
            Title = "Choose your Wild Arms 3 disc",
            UseNativeDialog = true,
        };
        AddChild(_picker);
        _choose.Pressed += () => _picker.PopupCenteredRatio(0.75f);
        _picker.FileSelected += path =>
        {
            _path.Text = path;
            _install.Disabled = false;
        };
        _install.Pressed += BeginInstall;
        _choose.GrabFocus();
    }

    private void BeginInstall()
    {
        _install.Disabled = true;
        _choose.Disabled = true;
        _progressSteps = 0;
        _progressBar.Value = 0;
        _message.Text = "Verifying and installing from your disc. This takes a minute...";
        string disc = _path.Text;
        _worker = Task.Run(() => Install(disc, message => Callable.From(() =>
        {
            _message.Text = message;
            _progressSteps = Math.Min(42, _progressSteps + 1);
            _progressBar.Value = _progressSteps;
        }).CallDeferred()));
    }

    public override void _Process(double delta)
    {
        if (_captureInstallerPath.Length > 0)
        {
            if (_captureDelayFrames > 0) { _captureDelayFrames--; return; }
            string outPath = _captureInstallerPath;
            _captureInstallerPath = "";
            Directory.CreateDirectory(Path.GetDirectoryName(outPath) ?? ".");
            SaveScreen(outPath);
            GD.Print("INSTALLER_CAPTURE_OK: " + outPath);
            GetTree().Quit(0);
            return;
        }
        if (_worker == null || !_worker.IsCompleted) return;
        string error = _worker.Result;
        _worker = null;
        if (error.Length != 0)
        {
            _message.Text = "Installation was not completed.\n\n" + error;
            _install.Disabled = false;
            _choose.Disabled = false;
            return;
        }
        _content.Reload();
        if (!_content.Installed)
        {
            _message.Text = _content.Failure;
            _install.Disabled = false;
            _choose.Disabled = false;
            return;
        }
        StartTitle();
    }

    /// <summary>Returns an empty string on success, otherwise a player-facing reason.</summary>
    private string Install(string disc, Action<string> progress)
    {
        try
        {
            var installation = new RetailInstallation(_content.GlobalRoot);
            installation.Install(disc, progress);
            _content.CallDeferred(RetailContent.MethodName.Reload);
            return "";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return error.Message;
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
