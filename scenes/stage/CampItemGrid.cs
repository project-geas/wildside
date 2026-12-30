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
    /// The camp menu window's own top margin, in game pixels.
    /// </summary>
    /// <remarks>
    /// The window carries a two pixel border and an eight pixel margin above its content, so the
    /// grid's own origin is ten pixels below the screen's top, while the rows are measured from
    /// the screen's edge.
    /// </remarks>
    /// <summary>
    /// The distance from the screen's top to the grid's own origin, in game pixels.
    /// </summary>
    /// <remarks>
    /// The grid sits inside the camp menu's window, below the window's tab bar, so its own
    /// origin is already some way down the screen, while the rows are placed from the screen's
    /// edge.  The rows are therefore lifted by this much.
    /// </remarks>
    public const float WindowTopMargin = 18f;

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
    /// <summary>
    /// The game screen's left edge in the grid's own coordinates.
    /// </summary>
    /// <remarks>
    /// The screen is centred in the viewport, and the grid sits inside the camp menu's window,
    /// whose own border and margin take sixteen pixels on its left.
    /// </remarks>
    private float MeasuredGameLeft()
    {
        if (_gameScale <= 0.05f) return 0f;
        if (GetViewport() is not { } viewport) return 0f;
        float screenWidth = viewport.GetVisibleRect().Size.X / _gameScale;
        float centred = (screenWidth - 640f) / 2f;
        // The grid is a child of the camp menu's window, so the screen's edge is the viewport's
        // centre less half the screen's width, less the grid's own distance from the viewport's
        // left edge -- which the window's border and margin account for.
        float gridLeft = GetGlobalRect().Position.X / _gameScale;
        return centred - gridLeft;
    }

    /// <summary>
    /// The distance from the screen's top to the grid's own origin, in game pixels.
    /// </summary>
    /// <remarks>
    /// The grid sits inside the camp menu's window, below the window's tab bar, so its own
    /// origin is already some way down the screen, while the rows are placed from the screen's
    /// edge.  The rows are therefore lifted by this much.
    /// </remarks>
    private float GridTopOffset()
    {
        if (_gameScale <= 0.05f) return 0f;
        return GetGlobalRect().Position.Y / _gameScale;
    }

    /// <summary>
    /// The camp menu window's own left margin, in game pixels.
    /// </summary>
    public const float WindowLeftMargin = 16f;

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
    /// <remarks>
    /// The longplay (WA3 part 2, t=3711 s) shows the row's frame at game y 52 and its labels just
    /// below, and the list's own frame at game y 103 with the first row's icon at game y 109.
    /// The grid sits inside the camp menu's window, whose own border and margin take sixteen
    /// pixels, so these are measured from the screen's edge.
    /// </remarks>
    public const float GameTabRowTop = 59.4f;

    /// <summary>
    /// The retail camp Item page's scrollbar, in the 640 by 448 game screen.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x002220E4</c>: the page draws its scrollbar at **x 600, y 12**, 164 wide
    /// and 180 tall, with the number of pages it holds as the last argument -- twenty-four for
    /// the item list (<c>li a0,600</c> / <c>li a1,12</c> / <c>li a2,164</c> / <c>li a3,180</c> at
    /// <c>0x002220E4</c> to <c>0x002220F0</c> and <c>li t1,24</c> at <c>0x002220F8</c>).  The
    /// longplay (WA3 part 2, t=3711 s) shows the narrow strip at game x 608 to 623 with a
    /// green marker at the top and the track running from game y 71 down the screen.
    /// </remarks>
    public const float ScrollbarX = 608f;
    public const float ScrollbarY = 71f;
    public const float ScrollbarWidth = 164f;
    public const float ScrollbarHeight = 180f;
    public const int ScrollbarPages = 24;

    /// <summary>
    /// Where the retail's item list begins, in the 640 by 448 game screen.
    /// </summary>
    /// <remarks>
    /// The longplay's camp Item page (WA3 part 2, t=3711 s) shows the list's own frame at
    /// game y 92 and the first row's icon at game y 95, so the list begins forty pixels
    /// below the camp menu's Use / Move / Sort row's frame at game y 52 -- and the grid, which
    /// sits inside the camp panel, has to start its rows there.
    /// </remarks>
    public const float GameListTop = 93.5f;

    /// <summary>
    /// Where the retail's item count is right-aligned, in the 640 by 448 game screen: the
    /// longplay shows the first column's count digits ending at x=178.
    /// </summary>
    public const float CountRightInset = 186f;

    /// <summary>
    /// Where the retail's item list's column rule is, in the 640 by 448 game screen.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3715 s) shows a thin rule between the first and second
    /// columns at game x 205 and another between the second and third at 385.
    /// </remarks>
    public const float ColumnRuleX = 205f;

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

    /// <summary>The camp Item list's column rules, the thin lines between the columns.</summary>
    private readonly ColorRect[] _columnRules = new ColorRect[2];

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
    /// <summary>Builds the camp Item list's column rules.</summary>
    public void BuildColumnRules()
    {
        for (int i = 0; i < _columnRules.Length; i++)
        {
            var rule = new ColorRect
            {
                Color = new Color(0.42f, 0.34f, 0.20f),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            AddChild(rule);
            _columnRules[i] = rule;
        }
    }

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

    /// <summary>
    /// Marks which of the retail's three tabs is active: 0 <c>Use</c>, 1 <c>Move</c>, 2 <c>Sort</c>.
    /// </summary>
    /// <remarks>
    /// SCUS_972.03 <c>0x00222088..0x002220A0</c>: the retail draws the **active** tab in a
    /// raised box -- ten or thirty-two wide at the tab's own x, which is sixteen, sixty-four or
    /// one hundred and twenty-eight -- and the longplay (WA3 part 2, t=3711 s) shows it that way:
    /// "Use" sits in a box at the row's left with "Move" and "Sort" beside it in the panel's own
    /// ink.  So the active tab is drawn in the panel's ink inside a light frame, and the tabs
    /// that are not active are the panel's ink on their own.
    /// </remarks>
    public void SetActiveTab(int active)
    {
        _activeTab = active;
        for (int i = 0; i < _tabLabels.Length; i++)
        {
            if (_tabLabels[i] is not { } tab) continue;
            // The retail draws the active tab in the panel's own ink inside a raised frame, and
            // the tabs that are not active in the panel's ink on their own.
            tab.AddThemeColorOverride("font_color", _ink);
            bool on = i == active;
            tab.AddThemeStyleboxOverride("normal", on ? ActiveTabFrame() : new StyleBoxEmpty());
            tab.AddThemeStyleboxOverride("focus", on ? ActiveTabFrame() : new StyleBoxEmpty());
            tab.AddThemeStyleboxOverride("hover", on ? ActiveTabFrame() : new StyleBoxEmpty());
            tab.AddThemeStyleboxOverride("pressed", on ? ActiveTabFrame() : new StyleBoxEmpty());
        }
    }

    /// <summary>
    /// The retail's frame round the camp Item submenu's active tab.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3711 s) shows "Use" inside a light frame on the row's
    /// parchment, and the disc draws the active tab in the panel's own ink.
    /// </remarks>
    private static StyleBoxFlat ActiveTabFrame() => new()
    {
        BgColor = new Color(0f, 0f, 0f, 0f),
        BorderColor = new Color(0.85f, 0.80f, 0.60f),
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        ContentMarginLeft = 3,
        ContentMarginRight = 3,
        ContentMarginTop = 1,
        ContentMarginBottom = 1,
    };

    /// <summary>The camp Item submenu's three tabs, at their own game pixels.</summary>
    private static readonly float[] TabGameX = [16f, 64f, 128f];

    /// <summary>Which of the camp Item submenu's three tabs is the active one.</summary>
    private int _activeTab = -1;

    /// <summary>The camp Item page's scrollbar's track.</summary>
    private Panel? _scrollTrack;

    /// <summary>The camp Item page's scrollbar's marker.</summary>
    private Panel? _scrollMarker;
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
            // The retail's cursor is a light BAND across the whole row: the longplay (WA3
            // part 2, t=3711 s) shows the chosen row's name and count on a pale ground with a
            // light rule above and below it, and the unchosen rows on the plain panel.
            var highlight = new Panel
            {
                MouseFilter = MouseFilterEnum.Ignore,
            };
            // The retail's chosen row is a **pale band** with a light rule above it: the
            // longplay (WA3 part 2, t=3711 s) shows the rule at (196, 180, 120) with a
            // brighter line under it at (255, 252, 192), and the band itself at
            // (251, 233, 174).
            var highlightStyle = new StyleBoxFlat
            {
                BgColor = new Color(251f / 255f, 233f / 255f, 174f / 255f, 0.95f),
                BorderColor = new Color(196f / 255f, 180f / 255f, 120f / 255f),
                BorderWidthLeft = 0,
                BorderWidthTop = 2,
                BorderWidthRight = 0,
                BorderWidthBottom = 0,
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
        // The camp Item page's scrollbar: SCUS_972.03 0x002220E4 draws it at x 600, y 12,
        // 164 wide and 180 tall.  The track is the narrow strip the longplay shows at game x 608
        // to 617, and the marker is the green block on it.
        _scrollTrack = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        _scrollTrack.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.15f, 0.11f),
            BorderColor = new Color(0.40f, 0.36f, 0.22f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
        });
        AddChild(_scrollTrack);
        _scrollMarker = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        _scrollMarker.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.20f, 0.52f, 0.20f),
            BorderColor = new Color(0.36f, 0.66f, 0.30f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
        });
        AddChild(_scrollMarker);
        Resized += LayoutRows;
    }

    /// <summary>
    /// Places the grid's rows again, which the scene asks for once the panel has its size.
    /// </summary>
    public void Relayout()
    {
        LayoutRows();
        // The grid's own size is only known once the window has laid out, and the rows are
        // placed against it, so the rows are placed again when the grid is resized.
        Resized -= LayoutRows;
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
        // The grid's own place in the window is not known until the window has laid out, so
        // the rows are placed against the grid's own origin plus the window's top margin.
        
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
        // The retail's camp item list has a thin rule between its columns: the longplay
        // (WA3 part 2, t=3715 s) shows it at game x 205 and 385.
        for (int r = 0; r < _columnRules.Length; r++)
        {
            if (_columnRules[r] is not { } rule) continue;
            rule.Position = new Vector2(
                (MeasuredGameLeft() + ColumnRuleX + r * GameColumnPitch) * scale,
                (GameListTop - GridTopOffset()) * scale);
            rule.Size = new Vector2(1f * scale, (Capacity * GameRowPitch) * scale);
        }
        float columnPitch = GameColumnPitch * scale;
        // Each row's cell spans the column, from the column's left edge to its right edge.
        float cellWidth = columnPitch;        for (int i = 0; i < Capacity; i++)
        {
            if (_cells[i] is not { } cell) continue;
            int column = i / Rows;
            int row = i % Rows;

            // The list begins at the retail's own game y, and the tab row takes the top of the
            // grid above it.  Every term here is in game pixels and is scaled once, so the
            // column's own inset and the screen's left edge are scaled with the pitches.
            cell.Position = new Vector2(
                (MeasuredGameLeft() + GameColumnInset) * scale + column * columnPitch,
                (GameListTop - GridTopOffset()) * scale + row * rowPitch);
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
                // column's count digits ending at x=186, with the column's own rule at x=205
                // and the second column's icon at x=216.
                count.Position = new Vector2((MeasuredGameLeft() + GameColumnInset + CountRightInset + column * GameColumnPitch) * scale - countWidth, 0f);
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
        // The disc draws each tab's label with its own width -- nine for Use, twelve for Move and
        // thirty-two for Sort ('li a2,9' / 'li a1,12' / 'li a3,32' at 0x00221FF4 / 0x00222014 /
        // 0x0022203C) -- so the active tab's frame wraps the word and not the whole slot.
        float[] tabWidths = [9f, 12f, 32f];
        for (int i = 0; i < _tabLabels.Length; i++)
        {
            if (_tabLabels[i] is not { } tab) continue;
            // The longplay's camp Item page (WA3 part 2, t=3711 s) shows the Use / Move / Sort
            // row's frame at game y 52, so the row's labels sit just below it.
            float w = i < tabWidths.Length ? tabWidths[i] : 32f;
            // The disc draws the three labels at game x 16, 64 and 128 (li a0,16 / li a0,64 /
            // li a0,128 at 0x00221FEC / 0x00222010 / 0x00222048), so they sit on a
            // forty-eight pixel pitch.
            tab.Position = new Vector2((MeasuredGameLeft() + 16f + i * 48f) * scale, (GameTabRowTop - GridTopOffset()) * scale);
            tab.Size = new Vector2(w * scale, 20f * scale);
        }
        // The camp Item page's scrollbar, at the disc's own place.
        if (_scrollTrack is { } track && _scrollMarker is { } marker)
        {
            // The disc's rectangle is the frame the scrollbar sits in; the longplay shows the
            // track itself as a narrow strip at game x 608 to 617.
            float x = (MeasuredGameLeft() + ScrollbarX) * scale;
            float y = (ScrollbarY - GridTopOffset()) * scale;
            float w = 10f * scale;
            float h = ScrollbarHeight * scale;
            track.Position = new Vector2(x, y);
            track.Size = new Vector2(w, h);
            // The marker is proportional: SCUS_972.03 0x00125810 takes the track's length
            // less twenty-four, scales it by the cursor's place along the track and divides
            // the result by the height less the number of pages, so the marker's size shrinks
            // as the list grows.
            float pages = Math.Max(1f, ScrollbarPages);
            float markerSize = Math.Max(6f * scale, pages * (ScrollbarHeight - 24f) * scale / (ScrollbarHeight - pages));
            marker.Position = new Vector2(x, y);
            marker.Size = new Vector2(w, markerSize);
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
        if (_icons[slot] is { } ic)
        {
            ic.Texture = icon;
            // The retail greys an item's icon with its name when the party has none of it.
            ic.Modulate = usable ? Colors.White : new Color(0.62f, 0.58f, 0.42f);
        }
        if (_names[slot] is { } n) n.Text = name;
        if (_counts[slot] is { } c) c.Text = count.ToString();
        if (_highlights[slot] is { } h) h.Visible = highlighted;
        // An item the party has none of is drawn in the retail's **dim** colours: the name in a
        // muted brown and the count in green.  The longplay (WA3 part 2, t=3711 s) shows
        // "Mini Carrot" with its count in a green ink of about (0, 85, 0) and its name in a
        // muted brown of about (99, 88, 53), where the owned rows read about (45, 25, 0) for
        // both the name and the count.
        Color nameInk = usable ? _ink : new Color(99f / 255f, 88f / 255f, 53f / 255f);
        Color countInk = usable ? _ink : new Color(0f, 85f / 255f, 0f);
        if (_names[slot] is { } nm) nm.AddThemeColorOverride("font_color", nameInk);
        if (_counts[slot] is { } ct) ct.AddThemeColorOverride("font_color", countInk);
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
