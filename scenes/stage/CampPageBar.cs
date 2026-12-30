using System;
using Godot;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// The retail camp menu's page tab bar: a row of tabs, each a 32 by 32 icon with the
/// active one boxed.
/// </summary>
/// <remarks>
/// <para>
/// Read off the retail disc (<c>SCUS_972.03 0x00228188..0x00228348</c>): the draw loop runs
/// up to ten tabs (<c>slti at,s0,10</c> at <c>0x00228288</c>), each tab's label comes from the
/// camp item menu's label table <c>0x002E3390</c> and each tab's icon from a per-tab byte at
/// <c>0x0066B968 + n</c> -- zero meaning no icon, otherwise the inline UI icon at
/// <c>0x0030B690 + n*480</c> (<c>v0 = v1*15; v0 *= 32</c> at <c>0x002282BC</c>), drawn 32 by
/// 32.
/// </para>
/// <para>
/// The longplay (WA3 part 2, t=3715 s) shows the retail's camp tab bar as the <c>Item</c> tab
/// -- a flask -- beside four icon-only tabs: a horn (ARM), a green swirl (Garden), a bird
/// (Mediums) and a star field (System/Save).  The <c>Item</c> tab's own icon is inline UI
/// icon <b>36</b> (<c>addiu s7,v0,17408</c> at <c>0x00226698</c>).
/// </para>
/// </remarks>
public sealed partial class CampPageBar : Control
{
    /// <summary>The retail camp menu's pages, in tab order.</summary>
    public enum CampPage
    {
        /// <summary>The item list and the party's status.</summary>
        Items = 0,
        /// <summary>The party's own status: the levels, the health and the condition.</summary>
        Status = 1,
        /// <summary>The ARM and the Guardian mediums.</summary>
        Arms = 2,
        /// <summary>The secret garden and the side quests.</summary>
        Garden = 3,
        /// <summary>The save, the system settings and the extras.</summary>
        System = 4,
        /// <summary>The Filgaia world map.</summary>
        WorldMap = 5,
    }

    /// <summary>How many pages the retail camp menu has.</summary>
    /// <remarks>
    /// The longplay's camp tab bar (WA3 part 2, t=5280 s) shows **six** tabs: the <c>Item</c> tab
    /// with its flask and the word "Item", and then five icon-only tabs -- a grey tablet (the
    /// party's status), the golden horn, the green swirl, the orange bird and the dark blue
    /// constellation.  The repo had five, and had no status page at all.
    /// </remarks>
    public const int PageCount = 6;

    /// <summary>
    /// The command icon each page's tab carries, read out of the disc and matched against
    /// the retail longplay's camp tab bar (WA3 part 2, t=5280 s).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The camp menu's page tabs are **32 by 32 command icons** from the executable's command
    /// icon table at <c>0x00301690</c> (1024 bytes each, drawn in <c>SYS.BIN</c>'s command
    /// palette), not the 24 by 20 inline UI icons the repo used to draw.  The longplay's camp
    /// bar (WA3 part 2, t=5280 s) shows the <c>Item</c> tab as a flask beside the word "Item",
    /// and then five icon-only tabs: a grey tablet, a golden horn, a green swirl, an orange bird
    /// and a dark blue constellation.
    /// </para>
    /// <para>
    /// The first five are command icons <b>17</b> (the flask), <b>12</b> (the grey tablet, the
    /// party's status), <b>13</b> (the golden horn), <b>16</b> (the green swirl) and <b>22</b>
    /// (the orange bird), each confirmed by rendering the disc's own pixels beside the
    /// footage's.  The sixth, the dark blue constellation, is **not** in the executable's command
    /// icon table nor in its inline UI icon table: it is a picture in the disc's
    /// <c>SShd</c> file -- the PS2 disc's own system data file, five thousand seven hundred and
    /// twenty bytes long with two hundred and fifty eight entries -- which the retail's own
    /// installer does not copy, so the System
    /// tab keeps a placeholder until that file can be read.
    /// </para>
    /// </remarks>
    public static readonly int[] TabCommandIcons = [17, 12, 13, 16, 22];

    /// <summary>
    /// The retail camp bar's tabs when the **Item** page is the active one: the Status page's
    /// own tab (the grey tablet) is **not** in that row.
    /// </summary>
    /// <remarks>
    /// The active page's tab is expanded, and the longplay (WA3 part 2, t=3711 s) shows the
    /// camp's Item page with the flask's tab, its tail carrying the word "Item", and then four
    /// icon-only tabs -- the golden horn, the green swirl, the orange bird and the dark blue
    /// constellation.  The grey tablet -- the Status page's tab -- is not among them.
    /// </remarks>
    public static readonly int[] TabCommandIconsItemActive = [17, 13, 16, 22, 22];

    /// <summary>
    /// The camp <c>Item</c> tab's own icon: command icon 17, the flask.
    /// </summary>
    /// <remarks>
    /// The retail reads it at a fixed offset from the command icon table
    /// (<c>addiu s7,v0,17408</c> at <c>0x00226698</c>), which is command icon 17.
    /// </remarks>
    public const int ItemTabCommandIcon = 17;

    /// <summary>
    /// The inline UI icon indexes to show, for the capture harness; the retail's own tabs use
    /// <see cref="TabCommandIcons"/>, and the harness widens this so every candidate icon can
    /// be compared against the footage.
    /// </summary>
    public static int[]? CaptureIconIndexes { get; set; }

    /// <summary>The page each tab belongs to, matching the retail's tab order.</summary>
    private static readonly string[] TabIconNames = ["Item", "Status", "Arm", "Garden", "Mediums", "System"];


    private readonly TextureRect[] _icons = new TextureRect[CaptureCapacity];
    private readonly Panel[] _frames = new Panel[CaptureCapacity];
    private readonly Label[] _labels = new Label[CaptureCapacity];

    /// <summary>The camp bar's own window: the dark band the tabs stand in.</summary>
    private Panel? _barWindow;

    /// <summary>The camp bar's active page's tab, the one that stands proud of the window.</summary>
    private Panel? _activeTab;

    /// <summary>The camp bar's active page's tab's shoulder, the slope of its tail.</summary>
    private Polygon2D? _activeTabShoulder;

    /// <summary>The camp bar's active page's tab's own shape, the panel with its shoulder.</summary>
    private Polygon2D? _activeTabShape;

    /// <summary>The camp bar's active page's tab's light rule under it.</summary>
    private ColorRect? _activeTabFoot;

    /// <summary>The camp <c>Item</c> tab's own label, the one the longplay shows beside its flask.</summary>
    public const string ItemTabLabel = "Item";

    /// <summary>The most tabs the capture harness can show at once.</summary>
    public const int CaptureCapacity = 32;

    /// <summary>True when the capture harness shows the 32 by 32 command icons instead.</summary>
    public static bool CaptureCommandIcons { get; set; }

    /// <summary>The camp menu's page the bar is showing.</summary>
    public int ActivePage { get; private set; }

    private RetailContent? _content;

    /// <summary>The font the bar's tab labels are drawn in.</summary>
    private Font? _font;

    /// <summary>
    /// Rebuilds the bar's tabs for the capture harness's icon set, if it changed since the
    /// bar was built.
    /// </summary>
    public void RebuildForCapture()
    {
        if (_content is null) return;
        // The old tabs are removed at once: QueueFree would leave them in the tree for a frame,
        // and the refresh that follows would still touch them.
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        Array.Clear(_frames, 0, _frames.Length);
        Array.Clear(_icons, 0, _icons.Length);
        Build(_content, Colors.White, Colors.Black);
        LayoutTabs();
        SetActivePage(ActivePage);
    }

    /// <summary>Builds the bar's five tabs.</summary>
    public void Build(RetailContent content, Color active, Color inactive, Font? font = null)
    {
        _content = content;
        _font = font;
        int tabs = Math.Min(CaptureIconIndexes is { } ci ? ci.Length : PageCount, CaptureCapacity);
        for (int i = 0; i < tabs; i++)
        {
            var frame = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            var style = new StyleBoxFlat
            {
                BgColor = new Color(0f, 0f, 0f, 0f),
                BorderColor = active,
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
            };
            frame.AddThemeStyleboxOverride("panel", style);
            var icon = new TextureRect
            {
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
                TooltipText = i < TabIconNames.Length ? TabIconNames[i] : $"Icon {i}",
            };
            // The retail's camp page tabs are the executable's 32 by 32 command icons
            // (0x00301690), confirmed against the longplay's camp bar: the flask, the grey
            // tablet, the golden horn, the green swirl and the orange bird are command icons
            // 17, 12, 13, 16 and 22.
            // The sixth, the dark blue constellation, is a picture in the disc's SShd file and
            // has no icon in the executable's tables, so that tab keeps its placeholder.
            frame.AddChild(icon);
            // SCUS_972.03 0x00228168..0x00228278: the retail's tab bar draws each tab's ICON and then
            // its LABEL beside it -- the icon 24 by 20 at the tab's own x plus fourteen and the label
            // at that x plus sixteen in a 32-wide box.  Only the Item tab carries a label; the four
            // icon-only tabs have none, which the longplay's camp bar (WA3 part 2, t=3715 s) shows as
            // the flask with the word "Item" beside it and then four bare icons.
            if (i == 0)
            {
                var label = new Label
                {
                    Name = "ItemTabLabel",
                    Text = ItemTabLabel,
                    MouseFilter = MouseFilterEnum.Ignore,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                if (_font is not null)
                {
                    label.AddThemeFontOverride("font", _font);
                    label.AddThemeFontSizeOverride("font_size", 16);
                }
                // The retail draws the active page's name in LIGHT ink on its dark tab.
                label.AddThemeColorOverride("font_color", new Color(0.98f, 0.94f, 0.80f));
                // The page's name is drawn over the tabs that follow it, so it is a child of
                // the bar itself rather than of the tab.
                AddChild(label);
                if (i < CaptureCapacity) _labels[i] = label;
            }
            AddChild(frame);
            if (i < CaptureCapacity) { _frames[i] = frame; _icons[i] = icon; }
        }
        // The camp bar's own window: a dark band with a light frame, and the active page's
        // tab standing proud of it on the left.  The longplay (WA3 part 2, t=3711 s) shows
        // the bar as a window from game x 38 to 607 and y 0 to 40, with the active tab at
        // game x 169 and its tail, which carries the page's name, running to 283.
        _barWindow = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        _barWindow.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            // The retail's bar window is a very dark brown, read off the longplay at
            // (16, 2, 0).
            BgColor = new Color(16f / 255f, 2f / 255f, 0f),
            BorderColor = new Color(0.80f, 0.74f, 0.56f),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
        });
        AddChild(_barWindow);
        // The active page's tab is a panel with a **shoulder**: its tail slopes down to the
        // bar's own top edge.  The longplay (WA3 part 2, t=3711 s) shows the panel's right
        // edge at game x 268 at its top (game y 16) and at 286 at its bottom (game y 34), so
        // the shoulder falls one game pixel for every one it rises.
        _activeTab = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        // The retail's active tab's own colours, read off the longplay (WA3 part 2, t=3711 s):
        // the panel at (48, 23, 0), the same dark brown as the bar's own frame, with a light
        // rule at (157, 133, 93) under it.
        _activeTab.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            // The shape carries the tab's own fill, so the panel draws only its left edge.
            BgColor = new Color(0f, 0f, 0f, 0f),
            BorderColor = new Color(157f / 255f, 133f / 255f, 93f / 255f),
            BorderWidthLeft = 2,
            BorderWidthRight = 0,
            BorderWidthTop = 2,
            // The retail's active tab has a **light rule under it**, so it reads as a tab
            // standing proud of the bar: the longplay shows it running from the tab's left
            // edge to the shoulder's foot.
            BorderWidthBottom = 0,
        });
        AddChild(_activeTab);
        // The tab's own shape: the panel with its **shoulder**, the tail's slope.  The
        // longplay (WA3 part 2, t=3711 s) shows the tab's right edge running from game x 261
        // at game y 10 down to game x 285 at game y 34, so the tab is narrower at its top
        // and wider at its bottom, and the page's name sits in the wide part.
        // The corner above the shoulder, in the bar window's own colour, so the tab's panel
        // appears to be cut by the slope.
        _activeTabShape = new Polygon2D
        {
            Color = new Color(48f / 255f, 23f / 255f, 0f),
        };
        AddChild(_activeTabShape);
        // The shoulder's own bright line, over the shape.
        _activeTabShoulder = new Polygon2D
        {
            Color = new Color(157f / 255f, 133f / 255f, 93f / 255f),
        };
        AddChild(_activeTabShoulder);
        // The light rule under the active tab.
        _activeTabFoot = new ColorRect
        {
            Color = new Color(157f / 255f, 133f / 255f, 93f / 255f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_activeTabFoot);
        // The tabs are drawn over the bar's own window, so the window is moved behind them.
        // The active tab's own panel is drawn over the window too, and its shape, its
        // shoulder and its foot over that.
        // The order is: the bar's own window, then the active tab's shape (its fill), then
        // the tabs, then the tab's shoulder and its foot over them.
        MoveChild(_barWindow, 0);
        MoveChild(_activeTabShape, 1);
        MoveChild(_activeTab, 2);
        MoveChild(_activeTabShoulder, 3);
        MoveChild(_activeTabFoot, 4);
        Resized += LayoutTabs;
    }

    /// <summary>Marks which page is active, boxing it as the retail does.</summary>
    public void SetActivePage(int page)
    {
        ActivePage = page;
        for (int i = 0; i < PageCount; i++)
        {
            if (_frames[i] is { } f && f.GetThemeStylebox("panel") is StyleBoxFlat sb)
                sb.BorderColor = i == page ? new Color(1f, 0.86f, 0.42f) : new Color(0.45f, 0.38f, 0.20f);
        }
        // The active page decides which tabs are in the row and where they sit, so the tabs
        // are laid out again.
        LayoutTabs();
    }

    /// <summary>The camp page tab bar's icon cell: the retail draws each tab's icon 32 by 32.</summary>
    public const int TabIconSize = 32;

    /// <summary>
    /// The camp page tab bar's tab pitch, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3715 s) shows the retail's four icon-only tabs' dark icon
    /// cells at game x 280, 328, 376 and 424, so the tabs sit on a forty-eight pixel pitch.
    /// </remarks>
    public const float TabPitch = 48f;

    /// <summary>
    /// The camp page tab bar's first icon-only tab's x, in game pixels.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The retail's camp bar draws the **active** page's tab expanded, carrying the page's
    /// name in its tail, and the pages that follow start after that tail.  The longplay
    /// (WA3 part 2, t=3711 s) shows the camp's Item page with the flask's tab at game x 169
    /// and its tail, which carries the word "Item", running to 283, and then the four
    /// icon-only tabs -- the horn, the swirl, the bird and the constellation -- at game x
    /// 281, 331, 379 and 428.
    /// </para>
    /// <para>
    /// The longplay's camp Status page (t=5280 s) shows a different bar: six equal cells at
    /// game x 169, 203, 257, 307, 360 and 413, with no name at all.
    /// </para>
    /// </remarks>
    public static readonly float[] TabGameX = [169f, 203f, 257f, 307f, 360f, 413f];

    /// <summary>
    /// The retail camp bar's tabs when the **Item** page is the active one.
    /// </summary>
    /// <remarks>
    /// The active page's tab is **expanded**: the longplay (WA3 part 2, t=3711 s) shows the
    /// camp's Item page with the flask's tab at game x 169 and its tail -- which carries the
    /// page's name -- running to 283, and then the four icon-only tabs at 281, 331, 379 and 428.
    /// The Status page's own tab (the grey tablet) has no place in that row: the expanded
    /// Item tab covers it.
    /// </remarks>
    public static readonly float[] TabGameXItemActive = [169f, 281f, 331f, 379f, 428f, 428f];

    /// <summary>
    /// The camp page tab bar's <c>Item</c> tab's x, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3715 s) shows the <c>Item</c> tab's dark icon cell at game
    /// x 188 to 220, so the tab's flask starts there; the word "Item" sits beside it and the
    /// five icon-only tabs follow.
    /// </remarks>
    public const float ItemTabX = 169f;

    /// <summary>
    /// The retail camp menu's tab bar's own window, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3711 s) shows the camp bar as a **window**: a dark band
    /// with a light frame from game x 38 to 607 and from game y 0 to 40, with the active
    /// page's tab standing proud of it on the left and the page's name in the tab's tail.
    /// </remarks>
    public const float BarWindowLeft = 38f;
    public const float BarWindowRight = 607f;
    public const float BarWindowTop = 0f;
    public const float BarWindowBottom = 40f;

    /// <summary>
    /// The retail camp menu's tab bar's active page's tab, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay shows the active tab's cell at game x 169 to 202 and the page's name in
    /// its tail from game x 202 to 283, with the tab's shoulder sloping down to the bar.
    /// </remarks>
    public const float ActiveTabLeft = 169f;
    public const float ActiveTabRight = 283f;

    /// <summary>
    /// The retail camp bar's active page's tab's **shoulder**, the slope of its tail.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3711 s) shows the active tab's panel with its right edge
    /// at game x 268 at the tab's own top (game y 16) and at game x 286 at its bottom (game
    /// y 34): the shoulder falls one game pixel for every one it rises.
    /// </remarks>
    public const float ActiveShoulderTopX = 261f;
    public const float ActiveShoulderTopY = 10f;
    public const float ActiveShoulderBottomX = 285f;
    public const float ActiveShoulderBottomY = 34f;

    /// <summary>The retail camp bar's active page's tab's own top, in game pixels.</summary>
    public const float ActiveTabTop = 10f;

    /// <summary>The retail camp bar's active page's tab's own bottom, in game pixels.</summary>
    public const float ActiveTabBottom = 40f;

    /// <summary>
    /// The retail camp menu's tab bar's active page's tab's cell, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay shows the active tab's icon cell -- the flask -- at game x 169 to 202,
    /// with the page's name in the tab's tail from 202 to 283.
    /// </remarks>
    public const float ActiveCellLeft = 169f;
    public const float ActiveCellWidth = 33f;

    /// <summary>
    /// The retail camp menu's tab bar's active page's name, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay shows the word "Item" in the active tab's tail, from game x 211 to 256.
    /// </remarks>
    public const float ActiveTitleLeft = 211f;

    /// <summary>
    /// The scale from the retail's 640 by 448 game screen to the bar's own pixels.
    /// </summary>
    /// <remarks>
    /// The camp menu's window is drawn in the viewport's own pixels, so the bar's game
    /// coordinates have to be scaled by the panel's own scale, the same way the camp item
    /// grid scales its rows.
    /// </remarks>
    public float GameScale
    {
        get => _gameScale;
        set
        {
            float clamped = value > 0.05f && value < 8f ? value : _gameScale;
            if (Mathf.IsEqualApprox(_gameScale, clamped)) return;
            _gameScale = clamped;
            LayoutTabs();
        }
    }

    private float _gameScale = 1f;

    /// <summary>
    /// The camp menu's own left edge within the viewport, in game pixels.
    /// </summary>
    /// <remarks>
    /// The game's 640 by 448 screen is scaled to the viewport and **centred** in it, so the
    /// screen's left edge is not the viewport's: the retail's world map draws its region list
    /// at <c>(PanelX - (640 - viewportWidth / scale) / 2) * scale</c>
    /// (<c>scenes/stage/StageScene.cs</c>, the world map's overlay refresh), and the camp menu's
    /// tab bar and item list use the same origin.
    /// </remarks>
    public float GameLeft
    {
        get => _gameLeft;
        set
        {
            if (Mathf.IsEqualApprox(_gameLeft, value)) return;
            _gameLeft = value;
            LayoutTabs();
        }
    }

    private float _gameLeft;

    /// <summary>
    /// The camp menu's own left edge, worked out from the viewport the bar sits in.
    /// </summary>
    /// <remarks>
    /// The screen's own width at the bar's scale is the viewport's width divided by the scale,
    /// and the screen is centred in the viewport, so the offset is half of what is left over.
    /// </remarks>
    /// <summary>
    /// The camp menu window's own left margin, in game pixels.
    /// </summary>
    /// <remarks>
    /// The retail's camp menu window carries a two pixel border and a fourteen pixel margin on
    /// its left edge.
    /// </remarks>
    public const float WindowLeftMargin = 9f;

    /// <summary>
    /// The game screen's left edge in the bar's own coordinates.
    /// </summary>
    /// <remarks>
    /// The screen is centred in the viewport, and the bar sits inside the camp menu's window,
    /// whose own border and margin take sixteen pixels on its left.  So the screen's edge is
    /// the viewport's centre less half the screen's width, less the window's own margin.
    /// </remarks>
    private float GameScreenLeft()
    {
        if (_gameScale <= 0.05f) return 0f;
        if (GetViewport() is not { } viewport) return 0f;
        float screenWidth = viewport.GetVisibleRect().Size.X / _gameScale;
        return (screenWidth - 640f) / 2f;
    }

    /// <summary>
    /// The game screen's left edge in the bar's own coordinates, taken from where the bar
    /// actually sits.
    /// </summary>
    /// <remarks>
    /// The bar is a child of the camp menu's window, so the screen's edge is the viewport's
    /// centre less half the screen's width, less the distance from the bar to the viewport's
    /// left edge -- which the window's own border and margin account for.
    /// </remarks>
    private float GameScreenLeftFromPlace()
    {
        if (_gameScale <= 0.05f) return 0f;
        if (GetViewport() is not { } viewport) return 0f;
        float screenWidth = viewport.GetVisibleRect().Size.X / _gameScale;
        float centred = (screenWidth - 640f) / 2f;
        float barLeft = GetGlobalRect().Position.X / _gameScale;
        return centred - barLeft;
    }

    /// <summary>
    /// Lays the five tabs out in a row, each 32 by 32 as the retail draws them.
    ///
    /// The retail's tab bar draws each tab's **icon and then its label**: the <c>Item</c> tab
    /// carries the flask and the word "Item" beside it at game x 188, and the four icon-only
    /// tabs follow on a forty-eight pixel pitch, their icons 32 by 32 at game x 280, 328, 376
    /// and 424 (WA3 part 2, t=3715 s).
    /// </summary>
    private void LayoutTabs()
    {
        if (Size.X <= 0f) return;
        int tabs = CaptureIconIndexes is { } ci ? ci.Length : PageCount;
        float scale = _gameScale;
        // The bar's own places are the **game screen's** own, and the bar sits inside the camp
        // window, whose own left margin takes the bar's content off the screen's edge, so the
        // screen's left edge less that margin is the offset.
        float left = GameScreenLeft() - WindowLeftMargin;

        // The bar's own window, in the game's own coordinates: the game screen is scaled to
        // the viewport and centred in it, so the screen's own left edge is added.
        if (_barWindow is { } window)
        {
            // The window and the tabs are placed in the same coordinates, so they line up.
            window.Position = new Vector2((left + BarWindowLeft) * scale, BarWindowTop * scale);
            window.Size = new Vector2((BarWindowRight - BarWindowLeft) * scale, (BarWindowBottom - BarWindowTop) * scale);
        }
        // The active page's tab, which stands proud of the window on the left.  It is drawn
        // as a polygon with its shoulder, so the panel's own right border is hidden and the
        // shape and its bright edge are drawn in its place.
        if (_activeTab is { } active)
        {
            float tabLeft = ActiveTabLeft;
            // The retail's active tab's panel starts at game y 10, not at the bar's own top.
            active.Position = new Vector2((left + tabLeft) * scale, (BarWindowTop + ActiveTabTop) * scale);
            active.Size = new Vector2(
                (ActiveTabRight - ActiveTabLeft) * scale,
                (ActiveTabBottom - ActiveTabTop) * scale);
            active.Visible = CaptureIconIndexes is null;
            if (active.GetThemeStylebox("panel") is StyleBoxFlat tabStyle)
                tabStyle.BorderWidthRight = 0;
        }
        // The tab's shape: its left edge straight down and its right edge the shoulder, from
        // game x 261 at game y 10 down to game x 285 at game y 34.
        if (_activeTabShape is { } shape)
        {
            shape.Visible = CaptureIconIndexes is null && ActivePage == 0;
            // The shape is the tab's own fill: it runs from the tab's left edge across to the
            // shoulder, and the shoulder falls from game x 261 at game y 10 to game x 285 at
            // game y 34.
            // The corner above the slope: the shoulder runs from game x 261 at game y 10 down
            // to game x 285 at game y 34, and the corner is the triangle between that line and
            // the tab's own top right corner.
            // The corner above the slope: the shoulder runs from game x 261 at game y 10 down
            // to game x 285 at game y 34, and the tab's own right edge is at game x 283.  So the
            // corner is the triangle between the slope and the tab's top right corner, and
            // the panel shows below the slope.
            // The shape is the tab's own fill, cut by the shoulder: its left edge is
            // straight down and its right edge falls from game x 261 at game y 10 to game x
            // 285 at game y 34.
            shape.Polygon = new Vector2[]
            {
                new Vector2(ActiveTabLeft * scale, ActiveShoulderTopY * scale),
                new Vector2(ActiveShoulderTopX * scale, ActiveShoulderTopY * scale),
                new Vector2(ActiveShoulderBottomX * scale, ActiveShoulderBottomY * scale),
                new Vector2(ActiveShoulderBottomX * scale, ActiveTabBottom * scale),
                new Vector2(ActiveTabLeft * scale, ActiveTabBottom * scale),
            };
            // The tab's panel ends at the bar's own bottom edge, so the shape is cut there.
            // The panel's own right edge is hidden, so the shape carries the tab's fill.
            shape.Position = new Vector2(left * scale, BarWindowTop * scale);
        }
        // The shoulder's own bright line, over the shape's edge.
        if (_activeTabShoulder is { } shoulder)
        {
            shoulder.Visible = CaptureIconIndexes is null && ActivePage == 0;
            // The shoulder's own light edge, a band two pixels wide along the slope.
            shoulder.Polygon = new Vector2[]
            {
                new Vector2(ActiveShoulderTopX * scale, ActiveShoulderTopY * scale),
                new Vector2((ActiveShoulderTopX + 2f) * scale, ActiveShoulderTopY * scale),
                new Vector2((ActiveShoulderBottomX + 2f) * scale, ActiveShoulderBottomY * scale),
                new Vector2(ActiveShoulderBottomX * scale, ActiveShoulderBottomY * scale),
            };
            shoulder.Position = new Vector2(left * scale, BarWindowTop * scale);
        }
        // The light rule under the active tab, from its left edge to the shoulder's foot.
        if (_activeTabFoot is { } foot)
        {
            foot.Visible = CaptureIconIndexes is null && ActivePage == 0;
            foot.Position = new Vector2((left + ActiveTabLeft) * scale, (BarWindowTop + 35f) * scale);
            foot.Size = new Vector2((ActiveShoulderBottomX - ActiveTabLeft) * scale, 2f * scale);
        }
        // The tab bar's coordinates are the game's own, and the game's screen is
        // centred in the viewport, so the screen's left edge is added.
        // The tabs' places are the **game screen's** own, and the bar sits inside the camp
        // window, so the screen's left edge less the bar's own place in it is the offset.
        // The bar's own place is measured from where the bar actually is, the same way the
        // camp item grid measures its own.
        for (int i = 0; i < tabs; i++)
        {
            if (_frames[i] is { } frame)
            {
                // The active page's tab is expanded, so the tabs that follow it move right.
                float[] tabXs = ActivePage == 1 ? TabGameX : TabGameXItemActive;
                float x = i < tabXs.Length ? tabXs[i] : tabXs[tabXs.Length - 1] + (i - tabXs.Length + 1) * TabPitch;
                frame.Position = new Vector2((x + left) * scale, 0f);
                frame.Size = new Vector2(TabIconSize * scale, MathF.Min(Size.Y, 40f * scale));
            }
            if (_icons[i] is { } ic)
            {
                // The Status page's own tab (the grey tablet) is only in the row when the
                // Status page is the active one: the expanded Item tab covers it.  So the
                // icons are chosen with the active page, not at build time.
                int[] cmdIcons = ActivePage == 1 ? TabCommandIcons : TabCommandIconsItemActive;
                int iconIndex = CaptureIconIndexes is { } cidx && i < cidx.Length
                    ? cidx[i]
                    : (i < cmdIcons.Length ? cmdIcons[i] : 0);
                if (_content is { } liveContent)
                {
                    if (CaptureCommandIcons)
                    {
                        // The capture harness shows the 32 by 32 command icons (0x00301690).
                        if (liveContent.LoadCommandIcon(iconIndex) is { } texCmd) ic.Texture = texCmd;
                    }
                    else if (liveContent.LoadCommandIcon(iconIndex) is { } texTab)
                    {
                        ic.Texture = texTab;
                    }
                    else if (liveContent.LoadInterfaceIcon(iconIndex) is { } tex) ic.Texture = tex;
                }
                // The camp bar's **sixth** tab is the dark blue constellation, which is a
                // picture in the disc's SShd file and not in the executable's own icon
                // tables.  It is not drawn rather than drawn with the wrong picture.
                if (i == 5 && !CaptureCommandIcons) ic.Texture = null;
                if (i == 0 && _labels[0] is { } lab)
                {
                    // The Item tab: the flask at the tab's own left, the word "Item" beside it.
                    // The icon is a child of the frame, so the frame's own two pixel border
                    // pushes it in: the offset takes that back out.
                    ic.Position = new Vector2(-4f * scale, 4f * scale);
                    ic.Size = new Vector2(TabIconSize * scale, TabIconSize * scale);
                    // The page's name sits in the active tab's tail, at the retail's own
                    // place: game x 211 to 256.  It is a child of the bar, so its place is
                    // measured from the bar's own left.
                    lab.Position = new Vector2(
                        (left + ActiveTitleLeft) * scale,
                        6f * scale);
                    lab.Size = new Vector2(46f * scale, 24f * scale);
                    // Only the Item page's tab carries the page's name: the longplay's camp
                    // Status page (t=5280 s) shows six equal cells with no name at all.
                    lab.Visible = ActivePage == 0;

                }
                else
                {
                    // The frame's border would push the icon two pixels in, so the offset
                    // takes it back out and the icon sits where the retail draws it.
                    ic.Position = new Vector2(-4f * scale, 4f * scale);
                    ic.Size = new Vector2(TabIconSize * scale, TabIconSize * scale);
                }
            }
        }
    }
}
