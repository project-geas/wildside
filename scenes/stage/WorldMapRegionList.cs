using System;
using System.Collections.Generic;
using Godot;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// The retail Filgaia World Map's region list: the names on the right of the map, twenty
/// pixels apart, with the chosen one in a lighter box.
/// </summary>
/// <remarks>
/// <para>
/// Read off the retail disc (<c>SCUS_972.03 0x0029ED60..0x0029EDEC</c>): the draw reads the region
/// name pointer table at <c>0x002D722C</c> -- which is entry 53 and onwards of the world's name
/// table at <c>0x002D7158</c> -- and lays the names out twenty pixels apart
/// (<c>addiu s2,s2,20</c> at <c>0x0029EDE4</c>, the name at <c>addiu a1,s2,16</c> at
/// <c>0x0029EDB8</c>).  The chosen region is drawn in a lighter box: the code flips a flag with
/// <c>xori v0,v0,1</c> at <c>0x0029EE20</c> and draws a 144 by 20 rectangle at the region's own
/// position.
/// </para>
/// <para>
/// The names are laid out in the **right panel's own coordinates**, not the screen's: the retail's
/// world map window is four 64-byte windows -- the frame at <c>+0</c>, the map's base picture slot
/// at <c>+64</c>, the overlay slot at <c>+128</c> and this region panel at <c>+192</c> (the
/// <c>jal 0x11D370</c> calls at <c>0x0029EBC0</c>, <c>0x0029EB6C</c>, <c>0x0029EB78</c> and
/// <c>0x0029EE34</c>) -- and the names are drawn inside the panel's own frame.  The longplay's
/// world map shows the panel's left border and the chosen region's box a little to the right of
/// it, so the list's own origin is that border, not the screen's.
/// </para>
/// <para>
/// The longplay (Wild Arms 3 part 2, t=3729 s, the Teleport Orb opened over the camp) shows the
/// map on the left and the regions on the right -- Midland Station, Westwood, East Highlands, Dune
/// Canyon and Southfarm -- with the chosen one in a lighter box.
/// </para>
/// </remarks>
public sealed partial class WorldMapRegionList : Control
{
    /// <summary>The retail world map's region names, in the disc's table order.</summary>
    private readonly List<string> _regions = [];

    /// <summary>The index of the region the world map's table holds first.</summary>
    public const int FirstRegionIndex = 53;

    /// <summary>The retail world map's region row pitch, in the 640 by 448 game screen.</summary>
    public const float RowPitch = 20f;

    /// <summary>
    /// The retail world map's region list's first row, in the **right panel's** own coordinates.
    ///
    /// The disc draws the names in the panel's frame, not the screen's: the loop at
    /// <c>0x0029EDA0</c> walks the region records and draws each name at <c>s2 + 16</c> with
    /// <c>s2</c> stepping by twenty (<c>addiu s2,s2,20</c> at <c>0x0029EDE4</c>), so the names sit
    /// at the panel's y 16, 36, 56, 76 and 96.  The **chosen** region's box is drawn at the
    /// panel's y twelve and is twenty tall (<c>li a1,12</c> and <c>li a3,20</c> at
    /// <c>0x0029EE04</c> and <c>0x0029EE10</c>), so the box sits a little above the first name.
    /// </summary>
    public const float FirstRowY = 16f;

    /// <summary>
    /// The retail world map's region list's left edge, in the **right panel's** own coordinates.
    ///
    /// The disc's highlight box for the chosen region is at the panel's x **sixteen**
    /// (<c>li a0,16</c> at <c>0x0029EE08</c>), 144 wide and 20 tall (<c>li a2,144</c> /
    /// <c>li a3,20</c> at <c>0x0029EE0C</c> / <c>0x0029EE10</c>), and the name is drawn fourteen
    /// pixels inside it (<c>addiu a1,v1,14</c> at <c>0x0029EE24</c>).  The longplay's world map
    /// (WA3 part 2, t=3729 s) measures the right panel's own border at game x 355 and the
    /// chosen box's left at 371, which is the panel's sixteen.
    /// </summary>
    public const float ListX = 16f;

    /// <summary>The retail world map's region list's width, in the 640 by 448 game screen.</summary>
    public const float ListWidth = 144f;

    /// <summary>
    /// How many of the retail's game pixels one of ours is worth.
    ///
    /// The region list is drawn in the game screen's own coordinates, so it needs the screen's
    /// own scale: the 448 game pixels of height map to the viewport's height.
    /// </summary>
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

    /// <summary>The retail world map's region list's text inset, in the right panel's coordinates.</summary>
    public const float TextInset = 14f;

    /// <summary>
    /// The right panel's origin in the 640 by 448 game screen, measured off the longplay.
    ///
    /// The retail draws the region names inside the world map window's fourth frame -- the right
    /// panel -- and not over the map itself.  The longplay's world map (WA3 part 2, t=3729 s) shows
    /// that panel's frame border at game x 355 to 356 and its top border at game y 90 to 94, with the
    /// chosen region's lighter box from game x 363 to 552 and its top edge at game y 93.
    /// </summary>
    public const float PanelX = 355f;

    /// <summary>The right panel's top in the 640 by 448 game screen, measured off the longplay.</summary>
    public const float PanelY = 82f;

    private readonly Label[] _labels = new Label[8];
    private readonly Panel[] _boxes = new Panel[8];

    /// <summary>The panel the names sit in, with the retail's own dotted border.</summary>
    private Panel? _panel;

    /// <summary>How many regions the list shows.</summary>
    public const int ShownRegions = 5;

    /// <summary>The region the list has selected.</summary>
    public int SelectedRegion { get; private set; }

    /// <summary>Builds the list's rows and the panel they sit in.</summary>
    /// <param name="font">The font the names are drawn in.</param>
    /// <param name="ink">The ink the names are drawn in.</param>
    /// <param name="selectedInk">The ink the chosen name is drawn in.</param>
    public void Build(Font? font, Color ink, Color selectedInk)
    {
        // The retail's world map's right panel has a **dotted border** round it: the longplay
        // (WA3 part 2, t=3729 s) shows a dashed light line round the whole panel.
        var panel = new Panel { Name = "RegionPanel", MouseFilter = MouseFilterEnum.Ignore, ZIndex = -1 };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0f),
            BorderColor = new Color(214f / 255f, 196f / 255f, 142f / 255f, 0.8f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
        });
        AddChild(panel);
        _panel = panel;
        for (int i = 0; i < ShownRegions; i++)
        {
            var box = new Panel { Name = $"RegionBox{i}", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            // The retail's chosen row is a **pale tan bar** with a light rule round it, not a
            // white box: the longplay (WA3 part 2, t=3729 s) shows it at (180, 155, 99).
            box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(180f / 255f, 155f / 255f, 99f / 255f, 0.92f),
                BorderColor = new Color(214f / 255f, 196f / 255f, 142f / 255f),
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
            });
            var label = new Label
            {
                Name = $"RegionLabel{i}",
                MouseFilter = MouseFilterEnum.Ignore,
                // The names are drawn over their own boxes.
                ZIndex = 1,
            };
            if (font is not null)
            {
                label.AddThemeFontOverride("font", font);
                label.AddThemeFontSizeOverride("font_size", 16);
            }
            label.AddThemeColorOverride("font_color", ink);
            AddChild(box);
            AddChild(label);
            _boxes[i] = box;
            _labels[i] = label;
        }
        Resized += LayoutRows;
    }

    /// <summary>
    /// Fills the list with the retail's region names and marks the chosen one.
    /// </summary>
    /// <param name="regionNames">The world's name table, entries 53 onwards being the regions.</param>
    /// <param name="selected">The chosen region, counted from the first region.</param>
    public void SetRegions(IReadOnlyList<string> regionNames, int selected)
    {
        SelectedRegion = selected;
        for (int i = 0; i < ShownRegions; i++)
        {
            int index = FirstRegionIndex + i;
            string name = index < regionNames.Count ? regionNames[index] : string.Empty;
            _regions.Add(name);
            if (_labels[i] is { } label) label.Text = name;
            if (_boxes[i] is { } box) box.Visible = i == selected;
            // The chosen region's name is in the same dark brown as the others: the longplay
            // shows its darkest ink at (52, 27, 0) against the pale bar.
            if (_labels[i] is { } lbl && i == selected)
                lbl.AddThemeColorOverride("font_color", new Color(52f / 255f, 27f / 255f, 0f));
        }
    }

    /// <summary>
    /// Lays the list out in the retail's geometry: twenty pixels a row, in the right panel's own
    /// coordinates (the disc draws the names inside the panel's frame, not the screen's).
    /// </summary>
    private void LayoutRows()
    {
        if (Size.X <= 0f || Size.Y <= 0f) return;
        float scale = GameScale > 0f ? GameScale : Size.Y / 448f;
        for (int i = 0; i < ShownRegions; i++)
        {
            float y = (FirstRowY + i * RowPitch) * scale;
            if (_panel is { } panel)
            {
                panel.Position = Vector2.Zero;
                panel.Size = new Vector2(Size.X, Size.Y);
            }
            if (_boxes[i] is { } box)
            {
                // The disc draws the chosen region's box at the panel's y twelve -- four pixels
                // above the first name -- and it is 144 wide and 20 tall
                // ('li a1,12' / 'li a2,144' / 'li a3,20' at 0x0029EE04 / 0x0029EE0C / 0x0029EE10).
                box.Position = new Vector2(ListX * scale, (y / scale) - 4f * scale);
                box.Size = new Vector2(ListWidth * scale, RowPitch * scale);
            }
            if (_labels[i] is { } label)
            {
                label.Position = new Vector2((ListX + TextInset) * scale, y);
                label.Size = new Vector2((ListWidth - TextInset) * scale, RowPitch * scale);
            }
        }
    }
}
