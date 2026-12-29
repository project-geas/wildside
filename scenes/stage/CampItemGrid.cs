using System;
using Godot;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// The retail camp <c>Item</c> page's list: a three-column grid of fifteen rows, filled
/// column by column, each row a 24 by 20 icon, the item's name and its count.
/// </summary>
/// <remarks>
/// <para>
/// Read off the retail disc (<c>SCUS_972.03 0x00221D50..0x00221F70</c>): the draw loop's
/// outer index is the column and the inner index the row, with <c>slti v0,s0,15</c> at
/// <c>0x00221F2C</c> bounding the row to fifteen and <c>addiu s4,s4,20</c> at
/// <c>0x00221F34</c> advancing the column by twenty pixels.  Each row's icon is the
/// executable's inline UI icon table at <c>0x0030B690</c> at <b>item id + 64</b>, 480 bytes
/// each, drawn 24 wide and 20 tall (<c>li a2,24; li a3,20</c> at <c>0x00221E94</c>).
/// </para>
/// <para>
/// The longplay of the retail camp <c>Item</c> page (Wild Arms 3 longplay part 2,
/// t=3715 s) shows exactly three columns of fifteen rows, each row an icon, a name and a
/// right-aligned count.
/// </para>
/// </remarks>
public sealed partial class CampItemGrid : Control
{
    /// <summary>The retail camp <c>Item</c> page's columns.</summary>
    public const int Columns = 3;

    /// <summary>The retail camp <c>Item</c> page's rows per column.</summary>
    public const int Rows = 15;

    /// <summary>How many items the grid can show at once.</summary>
    public const int Capacity = Columns * Rows;

    /// <summary>The grid's row text: the item's name and how many are held, or empty.</summary>
    private readonly string[] _rowText = new string[Capacity];

    private readonly Control[] _cells = new Control[Capacity];
    private readonly TextureRect[] _icons = new TextureRect[Capacity];
    private readonly Label[] _names = new Label[Capacity];
    private readonly Label[] _counts = new Label[Capacity];
    private readonly Panel[] _highlights = new Panel[Capacity];

    private Font? _font;
    private Color _ink = Colors.Black;

    /// <summary>The retail game screen's height in pixels.</summary>
    public const float GameScreenHeight = 448f;

    /// <summary>
    /// How many of the retail's game pixels one of ours is worth, set by the stage scene from the
    /// panel's own size.  The retail's camp item rows are twenty game pixels apart, so the scale
    /// has to come from the panel rather than from the grid's own height.
    /// </summary>
    public float GameScale
    {
        get => _gameScale;
        set
        {
            // The panel's size can be transiently wrong while the scene lays out, so the scale
            // is clamped to what the 640 by 448 screen can give.
            float clamped = value > 0.05f && value < 8f ? value : _gameScale;
            if (Mathf.IsEqualApprox(_gameScale, clamped)) return;
            _gameScale = clamped;
            LayoutRows();
        }
    }

    private float _gameScale = 1f;

    /// <summary>
    /// The camp menu's own left edge within the viewport, in game pixels.
    /// </summary>
    /// <remarks>
    /// The game's 640 by 448 screen is scaled to the viewport and **centred** in it, so the
    /// screen's left edge is not the viewport's.  The retail's world map draws its region list
    /// at <c>(PanelX - (640 - viewportWidth / scale) / 2) * scale</c>, and the camp menu's item
    /// list and tab bar use the same origin.
    /// </remarks>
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

    /// <summary>
    /// The camp menu's own left edge, worked out from the viewport the grid sits in.
    /// </summary>
    /// <remarks>
    /// The screen's own width at the grid's scale is the viewport's width divided by the scale,
    /// and the screen is centred in the viewport, so the offset is half of what is left over.
    /// </remarks>
    private float MeasuredGameLeft()
    {
        if (_gameScale <= 0.05f) return 0f;
        if (GetViewport() is not { } viewport) return 0f;
        float screenWidth = viewport.GetVisibleRect().Size.X / _gameScale;
        return (screenWidth - 640f) / 2f;
    }

    /// <summary>The retail camp item list's row pitch in the 640 by 448 game screen.</summary>
    public const float GameRowPitch = 20f;

    /// <summary>The retail camp Item submenu's tab row, in the 640 by 448 game screen.</summary>
    public const float GameTabRowHeight = 26f;

    /// <summary>
    /// Where the retail's Use / Move / Sort row sits, in the 640 by 448 game screen.
    /// </summary>
    /// <remarks>
    /// The longplay's camp Item page (WA3 part 2, t=3711 s) shows the row's frame at game
    /// y 52 and its labels just below, so the row sits twenty-one pixels below the grid's own
    /// top -- the grid starts where the camp panel's content does, and the panel's own title
    /// and margin take the rest.
    /// </remarks>
    public const float GameTabRowTop = 21f;

    /// <summary>
    /// Where the retail's item list begins, in the 640 by 448 game screen.
    /// </summary>
    /// <remarks>
    /// The longplay's camp Item page (WA3 part 2, t=3711 s) shows the list's own frame at game
    /// y 103 and the first row's icon at game y 109, so the list begins twenty-nine pixels
    /// below the camp menu's Use / Move / Sort row's frame at game y 52 -- and the grid, which
    /// sits inside the camp panel, has to start its rows there.
    /// </remarks>
    public const float GameListTop = 53f;

    /// <summary>
    /// Where the retail's item count is right-aligned, in the 640 by 448 game screen: the
    /// longplay shows the first column's count digits ending at x=178.
    /// </summary>
    public const float CountRightInset = 178f;

    /// <summary>
    /// The retail camp item list's first column's left edge, in the 640 by 448 game screen.
    ///
    /// The longplay's camp page (WA3 part 2, t=3715 s) shows the three columns' icons starting at
    /// game x 36, 216 and 396 -- a hundred and eighty pixels apart -- so the columns sit at fixed
    /// game positions rather than at equal shares of the panel.  The grid itself sits inside the
    /// camp panel, so this is the inset from the grid's own left edge.
    /// </summary>
    public const float GameColumnInset = 36f;

    /// <summary>The retail camp item list's column pitch, in the 640 by 448 game screen.</summary>
    public const float GameColumnPitch = 180f;

    /// <summary>
    /// What one grid row reads: the item's name and its count, or an empty string when the
    /// row is blank.
    /// </summary>
    public string RowText(int slot) => slot >= 0 && slot < Capacity ? _rowText[slot] : string.Empty;

    private readonly Label[] _tabLabels = new Label[3];

    /// <summary>The camp Item page's own five-tab row: the Sort submenu's entries.</summary>
    private readonly Label[] _sortLabels = new Label[5];

    /// <summary>
    /// The retail camp <c>Item</c> submenu's tab row: <c>Use</c>, <c>Move</c> and <c>Sort</c>
    /// (<c>SCUS_972.03 0x00221FE0..0x00222058</c>: the labels come from
    /// <c>0x002E3390[1..3]</c> and are drawn at sixteen, sixty-four and one hundred and
    /// twenty-eight pixels across), with the active one boxed.
    /// </summary>
    public void BuildTabs(Font? font, Color ink, string[] labels)
    {
        for (int i = 0; i < _tabLabels.Length; i++)
        {
            var tab = new Label
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            ApplyFont(tab, font, 14);
            tab.AddThemeColorOverride("font_color", ink);
            tab.Text = i < labels.Length ? labels[i] : string.Empty;
            AddChild(tab);
            _tabLabels[i] = tab;
            tab.SetMeta("camp_item_tab", i);
        }
        // The row's place is the retail's own, so it is laid out as soon as it is built.
        LayoutRows();
    }

    /// <summary>What one of the retail's three tabs reads.</summary>
    public string TabLabel(int index) => index >= 0 && index < _tabLabels.Length ? _tabLabels[index].Text : string.Empty;

    /// <summary>
    /// The camp Item page's **own** five-tab row: the Sort submenu's entries.
    ///
    /// The disc holds two camp label tables -- <c>0x002E3390</c> with the camp menu's nine labels
    /// (Item, Use, Move, Sort, Consumables, Gear, Event Items, Skill, FP Required) and
    /// <c>0x002E339C</c> with a second table of five (Sort, Consumables, Gear, Event Items,
    /// Skill).  The camp Item page draws its row from the second table: <c>0x002223C8</c> draws the
    /// row's frame at x 8, y -18, nine wide and thirty-two tall and then reads its labels from
    /// <c>0x002E339C</c> (<c>lw t0,13212(at)</c> at <c>0x002223BC</c>).
    /// </summary>
    public void BuildSortTabs(Font? font, Color ink, string[] labels)
    {
        for (int i = 0; i < _sortLabels.Length; i++)
        {
            var tab = new Label
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            ApplyFont(tab, font, 14);
            tab.AddThemeColorOverride("font_color", ink);
            tab.Text = i < labels.Length ? labels[i] : string.Empty;
            AddChild(tab);
            _sortLabels[i] = tab;
            tab.SetMeta("camp_item_sort_tab", i);
        }
    }

    /// <summary>What one of the camp Item page's own five tabs reads.</summary>
    public string SortTabLabel(int index) => index >= 0 && index < _sortLabels.Length ? _sortLabels[index].Text : string.Empty;

    /// <summary>
    /// Shows or hides the camp Item page's own row of five tabs, the Sort submenu's entries.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x00222370..0x002223D8</c>: the retail's camp Item page draws that row
    /// only in the submenu's state <b>3</b> -- <c>li v1,3</c> and
    /// <c>bne a0,v1,0x00222460</c> at <c>0x00222370</c> and <c>0x00222374</c> skip the whole
    /// block -- and it reads its five labels from the second camp label table at
    /// <c>0x002E339C</c> (<c>lw t0,13212(at)</c> at <c>0x002223BC</c>).  The longplay's camp Item
    /// page (WA3 part 2, t=3711 s) shows the row is **not** there: the page shows the camp
    /// menu's own Use / Move / Sort row above the item list and nothing else.
    /// </remarks>
    public void SetSortTabsVisible(bool visible)
    {
        for (int i = 0; i < _sortLabels.Length; i++)
            if (_sortLabels[i] is { } tab) tab.Visible = visible;
    }

    /// <summary>
    /// Whether the camp Item page's own row of five tabs is showing.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x00222370..0x002223D8</c>: the retail draws that row only in the Sort
    /// submenu's state <b>3</b>, so the camp Item page's own Use / Move / Sort row is the only
    /// row the longplay shows above the list.
    /// </remarks>
    public bool SortTabsVisible => _sortLabels.Length > 0 && _sortLabels[0] is { } first && first.Visible;

    /// <summary>Marks which of the retail's three tabs is active: 0 <c>Use</c>, 1 <c>Move</c>, 2 <c>Sort</c>.</summary>
    public void SetActiveTab(int active)
    {
        for (int i = 0; i < _tabLabels.Length; i++)
        {
            if (_tabLabels[i] is not { } tab) continue;
            tab.AddThemeColorOverride("font_color", i == active ? new Color(1f, 0.92f, 0.62f) : _ink);
        }
    }

    /// <summary>Builds the grid's rows: three columns of fifteen, each an icon, a name and a count.</summary>
    public void Build(Font? font, Color ink)
    {
        _font = font;
        _ink = ink;
        for (int i = 0; i < Capacity; i++)
        {
            // A plain Control, not a Container: the grid places every row itself, so the
            // children are positioned by hand below.
            var cell = new Control { MouseFilter = MouseFilterEnum.Ignore };
            // The retail's cursor is a light BOX around the whole row -- the longplay shows a
            // border round the icon, the name and the count, not a fill behind them.
            var highlight = new Panel
            {
                MouseFilter = MouseFilterEnum.Ignore,
            };
            var highlightStyle = new StyleBoxFlat
            {
                BgColor = new Color(0f, 0f, 0f, 0f),
                BorderColor = new Color(1f, 0.94f, 0.72f, 0.85f),
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
            };
            highlight.AddThemeStyleboxOverride("panel", highlightStyle);
            var icon = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            var name = new Label
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                ClipText = true,
            };
            ApplyFont(name, font, 13);
            name.AddThemeColorOverride("font_color", ink);
            var count = new Label { HorizontalAlignment = HorizontalAlignment.Right };
            ApplyFont(count, font, 13);
            count.AddThemeColorOverride("font_color", ink);
            cell.AddChild(highlight);
            cell.AddChild(icon);
            cell.AddChild(name);
            cell.AddChild(count);
            AddChild(cell);
            _cells[i] = cell;
            _highlights[i] = highlight;
            _icons[i] = icon;
            _names[i] = name;
            _counts[i] = count;
            cell.SetMeta("camp_item_slot", i);
            cell.SetMeta("camp_item_column", i / Rows);
            cell.SetMeta("camp_item_row", i % Rows);
        }
        Resized += LayoutRows;
    }

    /// <summary>
    /// Places the grid's rows: the retail's three columns of fifteen, the column pitch
    /// twenty pixels and the row pitch twenty pixels in the 640 by 448 game screen, scaled
    /// to the panel.
    /// </summary>
    private void LayoutRows()
    {
        if (Size.X <= 0f || Size.Y <= 0f) return;
        if (_font is null) return;
        
        float columnWidth = Size.X / Columns;
        // The retail's camp item list is laid out in the 640 by 448 game screen: the rows are
        // TWENTY pixels apart (addiu s4,s4,20 at 0x00221F34) and each row's count is drawn at
        // its base plus sixteen with the count's right edge at plus thirty-two (li a1,180 /
        // li a0,32 at 0x00221F24 / 0x00221ED8).  The grid is scaled from the game screen, so
        // the row pitch is the screen's twenty pixels times the grid's scale.
        float scale = GameScale > 0f ? GameScale : Size.Y / GameScreenHeight;
        // The retail's rows are twenty game pixels apart, always: the camp Item page's list
        // fills the screen and its fifteen rows a column simply run down it.
        float rowPitch = GameRowPitch * scale;
        // The columns are at fixed game positions, not equal shares of the panel: the longplay's
        // camp page (WA3 part 2, t=3715 s) shows the three columns' icons starting at game x 36,
        // 216 and 396 -- a hundred and eighty pixels apart -- with each row's count right-aligned
        // at the column's own right edge, at 178 for the first column and so on.
        float columnPitch = GameColumnPitch * scale;
        // Each row's cell spans the column, from the column's left edge to its right edge.
        float cellWidth = columnPitch;        for (int i = 0; i < Capacity; i++)
        {
            if (_cells[i] is not { } cell) continue;
            int column = i / Rows;
            int row = i % Rows;

            // The list begins at the retail's own game y, and the tab row takes the top of the
            // grid above it.
            cell.Position = new Vector2((MeasuredGameLeft() + GameColumnInset) + column * columnPitch, GameListTop * scale + row * rowPitch);
            cell.Size = new Vector2(cellWidth, rowPitch);
            // The retail's icon is 24 by 20 in the game screen, then the name, then the
            // right-aligned count at the column's right edge.
            float iconWidth = 24f * scale;
            float iconHeight = 20f * scale;
            float countWidth = 30f * scale;
            if (_icons[i] is { } icon)
            {
                icon.Position = new Vector2(0f, 0f);
                icon.Size = new Vector2(iconWidth, iconHeight);
            }
            if (_names[i] is { } name)
            {
                name.Position = new Vector2(iconWidth + 3f * scale, 0f);
                name.Size = new Vector2(Math.Max(10f, cellWidth - iconWidth - countWidth - 10f * scale), iconHeight);
                name.AddThemeFontSizeOverride("font_size", Math.Max(9, (int)MathF.Round(13f * scale)));
            }
            if (_counts[i] is { } count)
            {
                // The retail's count is right-aligned at the column's own right edge, well
                // inside the column so the next column's icon does not collide with it: in the
                // 640 by 448 game screen the longplay (WA3 part 2, t=3715 s) shows the first
                // column's count digits ending at x=178, with the second column's icon at x=184.
                count.Position = new Vector2((MeasuredGameLeft() + GameColumnInset + CountRightInset + column * columnPitch) * scale - countWidth, 0f);
                count.Size = new Vector2(countWidth, iconHeight);
                count.AddThemeFontSizeOverride("font_size", Math.Max(9, (int)MathF.Round(13f * scale)));
            }
            if (_highlights[i] is { } highlight)
            {
                highlight.Position = new Vector2(0f, 0f);
                highlight.Size = new Vector2(columnWidth, iconHeight);
            }
        }
        // The retail's tab row sits above the list: Use at sixteen pixels, Move at
        // sixty-four, Sort at one hundred and twenty-eight, in the 640 by 448 screen.  Those are
        // the camp MENU's own tabs -- the labels at 0x002E3390[1..3] -- and the camp Item page
        // has its own row of five, the Sort submenu's entries, from the second label table at
        // 0x002E339C (Sort, Consumables, Gear, Event Items, Skill).
        float tabPitch = 64f * scale;
        for (int i = 0; i < _tabLabels.Length; i++)
        {
            if (_tabLabels[i] is not { } tab) continue;
            // The longplay's camp Item page (WA3 part 2, t=3711 s) shows the Use / Move / Sort
            // row's frame at game y 52, so the row's labels sit just below it.
            tab.Position = new Vector2((16f + i * 64f) * scale, GameTabRowTop * scale);
            tab.Size = new Vector2(tabPitch, 20f * scale);
        }
        // The camp Item page's own five tabs, the Sort submenu's entries, in their own row under
        // the camp menu's Use / Move / Sort row.
        float sortPitch = 64f * scale;
        for (int i = 0; i < _sortLabels.Length; i++)
        {
            if (_sortLabels[i] is not { } tab) continue;
            tab.Position = new Vector2((8f + i * 64f) * scale, 20f * scale);
            tab.Size = new Vector2(sortPitch, 20f * scale);
        }
    }

    /// <summary>Hides every row, so a refill starts from an empty grid.</summary>
    public void ClearRows()
    {
        for (int i = 0; i < Capacity; i++)
        {
            _rowText[i] = string.Empty;
            if (_names[i] is { } n) n.Text = string.Empty;
            if (_counts[i] is { } c) c.Text = string.Empty;
            if (_icons[i] is { } ic) ic.Texture = null;
            if (_highlights[i] is { } h) h.Visible = false;
        }
    }

    /// <summary>
    /// Fills one grid slot: the icon, the name and the count.
    /// </summary>
    /// <param name="slot">The slot, 0..<see cref="Capacity"/>-1, counted column by column.</param>
    /// <param name="icon">The item's 24 by 20 icon, or null when the item has none.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="count">How many of the item are held.</param>
    /// <param name="highlighted">True when the row is the one under the cursor.</param>
    /// <summary>
    /// Fills one row of the grid: the item's icon, its name and its count.
    /// </summary>
    /// <param name="slot">The slot, counted column by column, fifteen rows to a column.</param>
    /// <param name="icon">The item's 24 by 20 icon.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="count">How many of the item the player holds.</param>
    /// <param name="highlighted">Whether the retail's cursor is on this row.</param>
    /// <param name="usable">
    /// Whether the item can be used where the player is standing.  The retail draws an item the
    /// rules do not allow in a dimmer colour -- <c>SCUS_972.03 0x00221EF0</c> picks colour **7** over
    /// colour **1** with <c>movz s1,a2,a3</c> on the item's own "not usable" flag, and the longplay
    /// (WA3 part 2, t=3715 s) shows exactly that: Mini Carrot, Seed Powder, Magicleaner, Clear Chime
    /// and Heart Leaf in a grey-green against the panel's brown for the rest.
    /// </param>
    public void SetRow(int slot, Texture2D? icon, string name, int count, bool highlighted, bool usable = true)
    {
        if (slot < 0 || slot >= Capacity) return;
        LayoutRows();
        _rowText[slot] = $"{name} {count}";
        if (_icons[slot] is { } ic) ic.Texture = icon;
        if (_names[slot] is { } n) n.Text = name;
        if (_counts[slot] is { } c) c.Text = count.ToString();
        if (_highlights[slot] is { } h) h.Visible = highlighted;
        // The retail's dim colour (7) against its own (1): the longplay's dimmed names read about
        // (88, 81, 48) where the rest read about (47, 26, 0).
        Color rowInk = usable ? _ink : new Color(0.35f, 0.32f, 0.19f);
        if (_names[slot] is { } nm) nm.AddThemeColorOverride("font_color", rowInk);
        if (_counts[slot] is { } ct) ct.AddThemeColorOverride("font_color", rowInk);
    }

    /// <summary>
    /// The retail's slot -> column and row: the slot is counted column by column, fifteen
    /// rows to a column.
    /// </summary>
    public static (int Column, int Row) SlotCell(int slot) => (slot / Rows, slot % Rows);

    private static void ApplyFont(Label label, Font? font, int fontSize)
    {
        if (font is null) return;
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", fontSize);
    }
}
