// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using Godot;
using Wol.Games.Wild3;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// The retail Enter Name window: the script's subsystem 0, which D50 calls once the Character Selection is taken, with
/// the Drifter to name in its variable 2 and the bust to show in its variable 3 (4 times the Drifter: D50 holds six
/// busts of each). Laid out in the console's 640 by 448
/// pixels as the longplay shows it: the "Enter Name" tab, the prompt, the name in its box, the four groups of letters
/// with the Drifter's bust faded into the corner, and the ←, →, Reset and OK buttons. The words are the executable's.
/// </summary>
public partial class StageScene
{
    private const string NamePrompt = ": Please enter a name.";

    // the four groups of letters, as the retail window sets them: column 20 pixels, row 21
    private static readonly (float X, string[] Rows)[] NameLetterGroups =
    [
        (92f, ["ABCDE", "FGHIJ", "KLMNO", "PQRST", "UVWXY", "Z"]),
        (216f, ["abcde", "fghij", "klmno", "pqrst", "uvwxy", "z"]),
        (340f, ["12345", "67890", " "]),
        (458f, [".:;?!", "*#/+-"]),
    ];

    private static readonly (string Text, Rect2 Box)[] NameButtons =
    [
        ("←", new Rect2(274f, 392f, 60f, 44f)),
        ("→", new Rect2(338f, 392f, 60f, 44f)),
        ("Reset", new Rect2(402f, 392f, 124f, 44f)),
        ("OK", new Rect2(530f, 392f, 76f, 44f)),
    ];

    private readonly record struct NameEntryItem(char Letter, int Button, Rect2 Box);

    private Control? _nameEntryPanel;
    private Label? _nameTabLabel;
    private Label? _namePromptLabel;
    private Panel? _nameBoxPanel;
    private readonly Label[] _nameSlots = new Label[Wild3World.MaxPasswordLength];
    private Panel? _nameCursorBox;
    private Panel? _nameItemBox;
    private TextureRect? _nameBust;
    private readonly List<NameEntryItem> _nameItems = [];
    private int _nameItem;
    private int _nameCursor;
    private int _nameMode;
    private int _nameDrifter;
    private int _nameExpectedAddr;
    private int _nameMaxLength = Wild3World.MaxDrifterNameLength;
    private string _nameDefault = "";

    /// <summary>True while the Enter Name / Arcana / Password window is up; the script waits on it.</summary>
    public bool NameEntryOpen => _nameEntryPanel?.Visible ?? false;

    /// <summary>Active retail <c>OpSubsystem 0</c> mode (<c>V[1]</c>: 0=Drifter, 1=NPC Name Tag, 2=Arcana, 3=Password).</summary>
    public int NameEntryMode => _nameMode;

    /// <summary>Retail tab title (<c>Enter Name</c>, <c>Enter Arcana</c>, or <c>Enter Password</c>).</summary>
    public string NameEntryTabText => _nameTabLabel?.Text ?? "";

    /// <summary>Maximum character count for the active mode (8 Drifter, 9 NPC, 12 Arcana, 15 Password).</summary>
    public int NameEntryMaxLength => _nameMaxLength;

    /// <summary>The text as it stands in the window.</summary>
    public string NameEntryText { get; private set; } = "";

    /// <summary>The prompt line: the Drifter's epithet, NPC's name, or executable's request.</summary>
    public string NameEntryPrompt => _namePromptLabel?.Text ?? "";

    /// <summary>The bust the window shows, or -1 for none.</summary>
    public int NameEntryBust { get; private set; } = -1;

    /// <summary>The letter or button the cursor is on: a letter, or ←, →, Reset or OK.</summary>
    public string NameEntrySelection => _nameItems.Count == 0 ? "" : _nameItems[_nameItem] is { Button: >= 0 } b ? NameButtons[b.Button].Text : _nameItems[_nameItem].Letter.ToString();

    private string RetailNameEntryLabel(int index, string fallback) =>
        _content.Executable is { NameEntryAndGardenLabels: { } labels } && index >= 0 && index < labels.Count && labels[index].Length > 0
            ? labels[index] : fallback;

    private Panel TanWindow(Rect2 box)
    {
        var stripes = Image.CreateEmpty(1, 4, false, Image.Format.Rgba8);
        for (int row = 0; row < 4; row++) stripes.SetPixel(0, row, row < 2 ? DialogueTan : DialogueStripe);
        var window = new Panel { Position = box.Position, Size = box.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        window.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = DialogueTan,
            BorderColor = DialogueEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        window.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(stripes),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            Position = new Vector2(3f, 7f),
            Size = box.Size - new Vector2(6f, 10f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        window.AddChild(new ColorRect { Color = DialogueEdge, Position = new Vector2(2f, 2f), Size = new Vector2(box.Size.X - 4f, 4f), MouseFilter = Control.MouseFilterEnum.Ignore });
        return window;
    }

    private Panel CursorBox()
    {
        var box = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(DialogueLight, 0.15f),
            DrawCenter = true,
            BorderColor = DialogueEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        return box;
    }

    private Label NameLabel(string text, Vector2 at, Vector2 size, int fontSize, HorizontalAlignment align = HorizontalAlignment.Center)
    {
        var label = new Label
        {
            Text = text,
            Position = at,
            Size = size,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(label, _content.CreateGodotFont(Wild3FontFace.Main24), fontSize);
        label.AddThemeColorOverride("font_color", DialogueInk);
        // the retail letters carry the dialogue's soft dark shadow down and to the right
        label.AddThemeColorOverride("font_shadow_color", new Color(DialogueInk, 0.45f));
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        return label;
    }

    private void BuildNameEntry()
    {
        _nameEntryPanel = new Control
        {
            Name = "EnterName",
            Visible = false,
            Size = new Vector2(640f, 448f),
            ZIndex = 11,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ImageTexture? retailTabTex = _content.LoadSysPicture(Wild3SysArchive.MarkBlock, Wild3SysArchive.MarkSheetWidth, Wild3SysArchive.WindowTabRect, Wild3SysArchive.WindowChromeClut, true);
        if (retailTabTex is not null)
        {
            _nameEntryPanel.AddChild(new TextureRect
            {
                Name = "RetailNameEntryTab",
                Texture = retailTabTex,
                Position = new Vector2(32f, 9f),
                Size = new Vector2(146f, 27f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        else
        {
            _nameEntryPanel.AddChild(new Polygon2D
            {
                Polygon = [new(34f, 36f), new(34f, 13f), new(38f, 10f), new(150f, 10f), new(176f, 36f)],
                Color = DialogueEdge,
            });
        }
        _nameTabLabel = new Label { Text = RetailNameEntryLabel(0, "Enter Name"), Position = new Vector2(42f, 12f), MouseFilter = Control.MouseFilterEnum.Ignore };
        ApplyFont(_nameTabLabel, _content.CreateGodotFont(Wild3FontFace.Compact16), 16);
        _nameTabLabel.AddThemeColorOverride("font_color", DialogueLight);
        _nameEntryPanel.AddChild(_nameTabLabel);

        _nameEntryPanel.AddChild(TanWindow(new Rect2(34f, 34f, 572f, 46f)));
        _namePromptLabel = NameLabel("", new Vector2(34f, 40f), new Vector2(572f, 36f), 17);
        _nameEntryPanel.AddChild(_namePromptLabel);

        _nameEntryPanel.AddChild(TanWindow(new Rect2(34f, 84f, 572f, 58f)));
        _nameBoxPanel = new Panel { Position = new Vector2(221f, 98f), Size = new Vector2(200f, 32f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _nameBoxPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(DialogueLight, 0.25f),
            BorderColor = DialogueEdge,
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        });
        _nameEntryPanel.AddChild(_nameBoxPanel);
        _nameCursorBox = CursorBox();
        _nameCursorBox.Size = new Vector2(26f, 28f);
        _nameEntryPanel.AddChild(_nameCursorBox);
        for (int i = 0; i < _nameSlots.Length; i++)
        {
            _nameSlots[i] = NameLabel("", new Vector2(225f + i * 24.5f, 98f), new Vector2(24f, 32f), 22);
            _nameEntryPanel.AddChild(_nameSlots[i]);
        }

        _nameEntryPanel.AddChild(TanWindow(new Rect2(34f, 146f, 572f, 242f)));
        _nameBust = new TextureRect
        {
            Position = new Vector2(606f - 4f - Wild3EventImage.BustWidth, 388f - 4f - Wild3EventImage.BustHeight),
            Size = new Vector2(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight),
            Modulate = new Color(1f, 1f, 1f, 0.4f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _nameEntryPanel.AddChild(_nameBust);
        _nameItems.Clear();
        foreach ((float x, string[] rows) in NameLetterGroups)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                for (int col = 0; col < rows[row].Length; col++)
                {
                    char ch = rows[row][col];
                    var box = new Rect2(x + col * 20f - 2f, 164f + row * 21f, ch == ' ' ? 60f : 20f, 21f);
                    _nameItems.Add(new NameEntryItem(ch, -1, box));
                    _nameEntryPanel.AddChild(NameLabel(ch == ' ' ? "SPC" : ch.ToString(), box.Position, box.Size, ch == ' ' ? 14 : 18));
                }
            }
        }
        for (int b = 0; b < NameButtons.Length; b++)
        {
            (string text, Rect2 box) = NameButtons[b];
            _nameEntryPanel.AddChild(TanWindow(box));
            _nameItems.Add(new NameEntryItem('\0', b, new Rect2(box.Position + new Vector2(10f, 10f), box.Size - new Vector2(20f, 16f))));
            _nameEntryPanel.AddChild(NameLabel(text, box.Position + new Vector2(0f, 4f), box.Size - new Vector2(0f, 4f), 18));
        }
        var promptStrip = new HBoxContainer
        {
            Name = "NameEntryPrompts",
            Position = new Vector2(36f, 405f),
            Size = new Vector2(232f, 22f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        promptStrip.AddThemeConstantOverride("separation", 6);
        FontFile? compactFont = _content.CreateGodotFont(Wild3FontFace.Compact16);
        foreach ((Wild3ButtonPrompt btn, string cap) in new[]
        {
            (Wild3ButtonPrompt.Circle, "Set"),
            (Wild3ButtonPrompt.Cross, "Del"),
            (Wild3ButtonPrompt.Start, "OK"),
        })
        {
            if (_content.LoadButtonPromptTexture(btn) is { } bTex)
            {
                promptStrip.AddChild(new TextureRect
                {
                    Texture = bTex,
                    CustomMinimumSize = new Vector2(28f, 14f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
            }
            var lbl = new Label { Text = cap, MouseFilter = Control.MouseFilterEnum.Ignore };
            ApplyFont(lbl, compactFont, 13);
            lbl.AddThemeColorOverride("font_color", DialogueLight);
            promptStrip.AddChild(lbl);
        }
        _nameEntryPanel.AddChild(promptStrip);

        // the cursor is drawn over the letters and the buttons
        _nameItemBox = CursorBox();
        _nameEntryPanel.AddChild(_nameItemBox);
        AddChild(_nameEntryPanel);
    }

    /// <summary>
    /// Opens the Enter Name window for Drifter <paramref name="drifter"/> with bust <paramref name="bust"/> of the
    /// stage's event image, the name as it stands and the cursor on A.
    /// </summary>
    public void OpenNameEntry(int drifter, int bust) => OpenNameEntryMode(0, drifter, bust);

    /// <summary>
    /// Opens retail <c>OpSubsystem 0</c> (<c>SCUS_972.03 0x00228DE8..0x002296FC</c>) in any of its four modes:
    /// <c>0</c>=Drifter Name (8 chars), <c>1</c>=NPC Name Tag (9 chars), <c>2</c>=Arcana Name (12 chars),
    /// <c>3</c>=Story Dungeon Password (15 chars, <paramref name="param"/>=dest buffer addr, <paramref name="bustOrExpected"/>=expected string addr).
    /// </summary>
    public void OpenNameEntryMode(int mode, int param, int bustOrExpected)
    {
        if (_nameEntryPanel is null) BuildNameEntry();
        if (_nameEntryPanel is null || _namePromptLabel is null || _nameBust is null) return;
        _nameMode = Math.Clamp(mode, 0, 3);
        _nameExpectedAddr = bustOrExpected;
        Wild3Catalog? catalog = _content.Catalog;
        string nameSuffix = RetailNameEntryLabel(8, NamePrompt);
        int bustToDecode = -1;

        switch (_nameMode)
        {
            case 0:
                _nameMaxLength = Wild3World.MaxDrifterNameLength;
                _nameDrifter = Math.Clamp(param, 0, Wild3World.DrifterCount - 1);
                _nameDefault = catalog is not null && _nameDrifter < catalog.PartyNames.Count ? catalog.PartyNames[_nameDrifter] : "";
                NameEntryText = _content.World.DrifterName(_nameDrifter) ?? _nameDefault;
                if (_nameTabLabel is not null) _nameTabLabel.Text = RetailNameEntryLabel(0, "Enter Name");
                _namePromptLabel.Text = ResolveRetailPrologueTitle(_nameDrifter) + nameSuffix;
                bustToDecode = bustOrExpected;
                break;

            case 1:
                _nameMaxLength = Wild3World.MaxNpcNameLength;
                _nameDrifter = Math.Clamp(param, 0, Wild3World.NpcNameCount - 1);
                _nameDefault = catalog?.ResolveSpeakerName(Wild3Catalog.PeopleNameBase + _nameDrifter) ?? "";
                NameEntryText = _content.World.NpcName(_nameDrifter) ?? _nameDefault;
                if (_nameTabLabel is not null) _nameTabLabel.Text = RetailNameEntryLabel(0, "Enter Name");
                _namePromptLabel.Text = (NameEntryText.Length > 0 ? NameEntryText : _nameDefault) + nameSuffix;
                bustToDecode = bustOrExpected;
                break;

            case 2:
                _nameMaxLength = Wild3World.MaxArcanaNameLength;
                _nameDrifter = Math.Clamp(param, 0, Wild3Catalog.ArcanaNameCount - 1);
                _nameDefault = catalog is not null && _nameDrifter < catalog.ArcanaNames.Count ? catalog.ArcanaNames[_nameDrifter] : "";
                NameEntryText = _content.World.ArcanaName(_nameDrifter) ?? _nameDefault;
                if (_nameTabLabel is not null) _nameTabLabel.Text = RetailNameEntryLabel(18, "Enter Arcana");
                _namePromptLabel.Text = RetailNameEntryLabel(19, "Please enter the Arcana name.");
                break;

            case 3:
                _nameMaxLength = Wild3World.MaxPasswordLength;
                _nameDrifter = param; // destination buffer address in stage EventImage (V[2])
                _nameDefault = "";
                NameEntryText = "";
                if (_nameTabLabel is not null) _nameTabLabel.Text = RetailNameEntryLabel(10, "Enter Password");
                _namePromptLabel.Text = RetailNameEntryLabel(9, "Please enter a password.");
                break;
        }

        _nameCursor = Math.Max(0, Math.Min(NameEntryText.Length, _nameMaxLength) - 1);
        byte[]? rgba = bustToDecode >= 0 ? _eventImage?.DecodeBust(bustToDecode) : null;
        _nameBust.Texture = rgba is null ? null
            : ImageTexture.CreateFromImage(Image.CreateFromData(Wild3EventImage.BustWidth, Wild3EventImage.BustHeight, false, Image.Format.Rgba8, rgba));
        NameEntryBust = rgba is null ? -1 : bustToDecode;
        // the window opens with the cursor on A, as the longplay shows
        _nameItem = 0;
        _nameEntryPanel.Visible = true;
        LayOverPicture(_nameEntryPanel);
        RefreshNameEntry();
    }

    private void RefreshNameEntry()
    {
        if (_nameCursorBox is null || _nameItemBox is null) return;
        float step = _nameMaxLength <= Wild3World.MaxDrifterNameLength ? 24.5f : 23.0f;
        float boxWidth = _nameMaxLength <= Wild3World.MaxDrifterNameLength ? 200f : _nameMaxLength * step + 10f;
        float startX = _nameMaxLength <= Wild3World.MaxDrifterNameLength ? 225f : (640f - _nameMaxLength * step) * 0.5f;
        if (_nameBoxPanel is not null)
        {
            _nameBoxPanel.Position = new Vector2(_nameMaxLength <= Wild3World.MaxDrifterNameLength ? 221f : startX - 5f, 98f);
            _nameBoxPanel.Size = new Vector2(boxWidth, 32f);
        }
        for (int i = 0; i < _nameSlots.Length; i++)
        {
            _nameSlots[i].Visible = i < _nameMaxLength;
            _nameSlots[i].Position = new Vector2(startX + i * step, 98f);
            _nameSlots[i].Text = i < _nameMaxLength && i < NameEntryText.Length ? NameEntryText[i].ToString() : "";
        }
        _nameCursor = Math.Clamp(_nameCursor, 0, Math.Max(0, _nameMaxLength - 1));
        _nameCursorBox.Position = new Vector2((_nameMaxLength <= Wild3World.MaxDrifterNameLength ? 224f : startX - 1f) + _nameCursor * step, 100f);
        Rect2 box = _nameItems[_nameItem].Box;
        _nameItemBox.Position = box.Position;
        _nameItemBox.Size = box.Size;
    }

    /// <summary>Moves the cursor to the nearest letter or button in direction (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public void MoveNameEntry(int dx, int dy)
    {
        Vector2 from = _nameItems[_nameItem].Box.GetCenter();
        var direction = new Vector2(dx, dy);
        int best = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < _nameItems.Count; i++)
        {
            Vector2 step = _nameItems[i].Box.GetCenter() - from;
            float along = step.Dot(direction);
            if (along <= 0.5f) continue;
            float across = Mathf.Abs(step.Dot(new Vector2(direction.Y, direction.X)));
            float score = along + across * 3f;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        if (best >= 0 && best != _nameItem)
        {
            _nameItem = best;
            PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
        }
        RefreshNameEntry();
    }

    /// <summary>Takes the letter or button under the cursor, as Circle does.</summary>
    public void PressNameEntry()
    {
        NameEntryItem item = _nameItems[_nameItem];
        switch (item.Button)
        {
            case 0:
                _nameCursor = Math.Max(0, _nameCursor - 1);
                PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
                break;
            case 1:
                _nameCursor = Math.Min(Math.Min(NameEntryText.Length, _nameMaxLength - 1), _nameCursor + 1);
                PlayRetailUiSfx(Wild3Executable.UiCursorSfxId);
                break;
            case 2:
                NameEntryText = _nameDefault;
                _nameCursor = Math.Max(0, Math.Min(NameEntryText.Length, _nameMaxLength) - 1);
                PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
                break;
            case 3:
                ConfirmNameEntry();
                return;
            default:
                TypeNameEntry(item.Letter);
                break;
        }
        RefreshNameEntry();
    }

    /// <summary>Writes <paramref name="letter"/> at the cursor and moves the cursor on.</summary>
    public void TypeNameEntry(char letter)
    {
        int pos = Math.Clamp(_nameCursor, 0, Math.Max(0, _nameMaxLength - 1));
        char[] name = NameEntryText.PadRight(pos + 1).ToCharArray();
        name[pos] = letter;
        string updated = new string(name);
        NameEntryText = letter == ' ' ? updated : updated.TrimEnd();
        if (NameEntryText.Length > _nameMaxLength) NameEntryText = NameEntryText[.._nameMaxLength];
        _nameCursor = Math.Min(pos + 1, _nameMaxLength - 1);
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        RefreshNameEntry();
    }

    /// <summary>Takes back the letter before the cursor, as Cross does.</summary>
    public void EraseNameEntry()
    {
        if (NameEntryText.Length == 0)
        {
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            return;
        }
        // on the last letter (or past it) Cross takes that letter; inside the name it takes the one before the cursor
        int at = _nameCursor >= NameEntryText.Length - 1 ? NameEntryText.Length - 1 : Math.Max(0, _nameCursor - 1);
        NameEntryText = NameEntryText.Remove(at, 1);
        _nameCursor = at;
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        RefreshNameEntry();
    }

    /// <summary>Cancels the active Enter Name / Arcana / Password window without saving (writes retail <c>ACC=0</c>, or <c>ACC=1</c> mismatch for Password).</summary>
    public void CancelNameEntry()
    {
        if (!NameEntryOpen) return;
        _eventVm?.SetAccumulator(_nameMode == 3 ? 1 : 0);
        PlayRetailUiSfx(Wild3Executable.UiCancelSfxId);
        if (_nameEntryPanel is not null) _nameEntryPanel.Visible = false;
    }

    /// <summary>Commits the active Enter Name / NPC Name Tag / Enter Arcana / Enter Password window and writes retail <c>ACC</c> (<c>0x002295B4..0x002296E8</c>).</summary>
    public void ConfirmNameEntry()
    {
        string name = NameEntryText.Trim();
        if (name.Length == 0 || _content.Catalog is not { } catalog)
        {
            PlayRetailUiSfx(Wild3Executable.UiErrorSfxId);
            return;
        }
        switch (_nameMode)
        {
            case 0:
                _content.World.NameDrifter(catalog, _nameDrifter, name);
                _eventVm?.SetAccumulator(1);
                break;
            case 1:
                _content.World.NameNpc(catalog, _nameDrifter, name, consumeNameTag: true);
                _eventVm?.SetAccumulator(1);
                break;
            case 2:
                _content.World.NameArcana(_nameDrifter, name);
                _eventVm?.SetAccumulator(1);
                break;
            case 3:
                _eventVm?.WriteImageString(_nameDrifter, name);
                string expected = (_eventVm?.ReadImageString(_nameExpectedAddr) ?? "").Trim();
                bool matched = expected.Length > 0 && string.Equals(name, expected, StringComparison.Ordinal);
                _eventVm?.SetAccumulator(matched ? 0 : 1);
                break;
        }
        PlayRetailUiSfx(Wild3Executable.UiConfirmSfxId);
        if (_nameEntryPanel is not null) _nameEntryPanel.Visible = false;
        if (_prologueTaken && _prologuePanel is not null) _prologuePanel.Visible = false;
        _prologueTaken = false;
    }

    private bool HandleNameEntryInput(InputEvent @event)
    {
        if (!NameEntryOpen) return false;
        if (@event.IsActionPressed("ps_left")) MoveNameEntry(-1, 0);
        else if (@event.IsActionPressed("ps_right")) MoveNameEntry(1, 0);
        else if (@event.IsActionPressed("ps_up")) MoveNameEntry(0, -1);
        else if (@event.IsActionPressed("ps_down")) MoveNameEntry(0, 1);
        else if (@event.IsActionPressed("ps_circle")) PressNameEntry();
        else if (@event.IsActionPressed("ps_cross")) EraseNameEntry();
        else if (@event.IsActionPressed("ps_triangle")) CancelNameEntry();
        else if (@event.IsActionPressed("ps_start"))
        {
            _nameItem = _nameItems.FindIndex(item => item.Button == 3);
            RefreshNameEntry();
        }
        GetViewport().SetInputAsHandled();
        return true;
    }
}
