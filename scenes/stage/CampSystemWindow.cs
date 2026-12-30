using System;
using System.Collections.Generic;
using Godot;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// The camp menu's SYSTEM page: the **System window** with the retail's own settings, in the
/// retail's own places.
/// </summary>
/// <remarks>
/// <para>
/// The disc puts the camp's System page's window at **game x 92 and y 144** (`li a0,92` /
/// `li a1,144` at `0x00226E1C` / `0x00226E20`) and draws its first row's label at game x 180
/// and y -18 relative to that (`li a0,180` / `li a1,-18` at `0x00226E90` / `0x00226E94`), with
/// the row's box nine wide and thirty-two tall (`li a2,9` / `li a3,32`).
/// </para>
/// <para>
/// The settings themselves are the disc's own words: the table at <c>0x002E36BC</c> holds the
/// nine triples of the setting and its two values -- Controller (Normal, Customize), Sound
/// (Stereo, Mono), Compass (ON, OFF), Battle Speed (Normal, Turbo), Battle Command (Neutral,
/// Fixed), Cursor (Return, Memory), Screen (Normal, Customize), Screen Saver (ON, OFF) and Load.
/// </para>
/// </remarks>
public sealed partial class CampSystemWindow : Control
{
    /// <summary>The window's left edge in the 640 by 448 game screen.</summary>
    public const int WindowLeft = 92;

    /// <summary>The window's top edge in the 640 by 448 game screen.</summary>
    public const int WindowTop = 144;

    /// <summary>The first row's label's left edge, relative to the window.</summary>
    public const int RowLabelLeft = 88;

    /// <summary>The first row's label's top edge, relative to the window.</summary>
    public const int RowLabelTop = -18;

    /// <summary>How many rows the retail's System window has.</summary>
    public const int RowCount = 9;

    /// <summary>The rows' pitch in game pixels.</summary>
    public const int RowPitch = 20;

    private readonly Panel[] _rows = new Panel[RowCount];
    private readonly Label[] _labels = new Label[RowCount];
    private readonly Label[] _values = new Label[RowCount];

    private Font? _font;

    /// <summary>How many game pixels one of ours is worth.</summary>
    public float GameScale
    {
        get => _gameScale;
        set
        {
            float clamped = value > 0.05f && value < 8f ? value : _gameScale;
            if (Mathf.IsEqualApprox(_gameScale, clamped)) return;
            _gameScale = clamped;
            LayoutRows();
        }
    }

    private float _gameScale = 1f;

    /// <summary>The camp menu's own left edge within the viewport, in game pixels.</summary>
    public float GameLeft
    {
        get => _gameLeft;
        set
        {
            if (Mathf.IsEqualApprox(_gameLeft, value)) return;
            _gameLeft = value;
            LayoutRows();
        }
    }

    private float _gameLeft;

    /// <summary>Builds the window's nine rows.</summary>
    public void Build(Font? font)
    {
        _font = font;
        for (int i = 0; i < RowCount; i++)
        {
            var row = new Panel { Name = $"SystemRow{i}", MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0f, 0f, 0f, 0f),
                BorderColor = new Color(0.84f, 0.77f, 0.54f, 0.55f),
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
            });
            var label = new Label
            {
                Name = $"SystemRowLabel{i}",
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (font is not null)
            {
                label.AddThemeFontOverride("font", font);
                label.AddThemeFontSizeOverride("font_size", 14);
            }
            label.AddThemeColorOverride("font_color", new Color(52f / 255f, 27f / 255f, 0f));
            var value = new Label
            {
                Name = $"SystemRowValue{i}",
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (font is not null)
            {
                value.AddThemeFontOverride("font", font);
                value.AddThemeFontSizeOverride("font_size", 14);
            }
            value.AddThemeColorOverride("font_color", new Color(52f / 255f, 27f / 255f, 0f));
            row.AddChild(label);
            row.AddChild(value);
            AddChild(row);
            _rows[i] = row;
            _labels[i] = label;
            _values[i] = value;
        }
        LayoutRows();
    }

    /// <summary>
    /// Fills the window with the retail's settings and the values they are set to.
    /// </summary>
    /// <param name="labels">The disc's nine triples of setting and value.</param>
    /// <param name="choices">The chosen value for each setting, by its index.</param>
    public void SetSettings(IReadOnlyList<string> labels, IReadOnlyList<string> choices)
    {
        for (int i = 0; i < RowCount; i++)
        {
            if (i >= _labels.Length) break;
            string setting = i < labels.Count ? labels[i] : string.Empty;
            string choice = i < choices.Count ? choices[i] : string.Empty;
            _labels[i].Text = setting;
            _values[i].Text = choice;
        }
    }

    /// <summary>Lays the nine rows out in the retail's own geometry.</summary>
    private void LayoutRows()
    {
        if (_gameScale <= 0.05f) return;
        for (int i = 0; i < RowCount; i++)
        {
            float top = (WindowTop + RowLabelTop + i * RowPitch) * _gameScale;
            _rows[i].Position = new Vector2((_gameLeft + WindowLeft) * _gameScale, top);
            _rows[i].Size = new Vector2(280f * _gameScale, RowPitch * _gameScale);
            _labels[i].Position = new Vector2(RowLabelLeft * _gameScale, 0f);
            _labels[i].Size = new Vector2(110f * _gameScale, RowPitch * _gameScale);
            _values[i].Position = new Vector2((RowLabelLeft + 116f) * _gameScale, 0f);
            _values[i].Size = new Vector2(150f * _gameScale, RowPitch * _gameScale);
        }
    }
}
