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
            int iconIndex = CaptureIconIndexes is { } cidx && i < cidx.Length
                ? cidx[i]
                : (i < TabCommandIcons.Length ? TabCommandIcons[i] : 0);
            if (CaptureCommandIcons)
            {
                // The capture harness shows the 32 by 32 command icons (0x00301690).
                if (content.LoadCommandIcon(iconIndex) is { } texCmd) icon.Texture = texCmd;
            }
            else if (i < TabCommandIcons.Length && content.LoadCommandIcon(iconIndex) is { } texTab)
            {
                icon.Texture = texTab;
            }
            else if (content.LoadInterfaceIcon(iconIndex) is { } tex) icon.Texture = tex;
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
                label.AddThemeColorOverride("font_color", inactive);
                frame.AddChild(label);
                if (i < CaptureCapacity) _labels[i] = label;
            }
            AddChild(frame);
            if (i < CaptureCapacity) { _frames[i] = frame; _icons[i] = icon; }
        }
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
    /// The longplay (WA3 part 2, t=5280 s) shows the camp bar's six icons' dark cells at game
    /// x 187, 233, 283, 331, 378 and 427 -- the <c>Item</c> tab first, then the status tab,
    /// then the four icon-only tabs on a forty-eight pixel pitch.
    /// </remarks>
    public static readonly float[] TabGameX = [187f, 233f, 283f, 331f, 378f, 427f];

    /// <summary>
    /// The camp page tab bar's <c>Item</c> tab's x, in game pixels.
    /// </summary>
    /// <remarks>
    /// The longplay (WA3 part 2, t=3715 s) shows the <c>Item</c> tab's dark icon cell at game
    /// x 188 to 220, so the tab's flask starts there; the word "Item" sits beside it and the
    /// five icon-only tabs follow.
    /// </remarks>
    public const float ItemTabX = 188f;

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
    public const float WindowLeftMargin = 16f;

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
        return (screenWidth - 640f) / 2f - WindowLeftMargin;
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
        for (int i = 0; i < tabs; i++)
        {
            if (_frames[i] is { } frame)
            {
                // The tab bar's coordinates are the game's own, and the game's screen is
                // centred in the viewport, so the screen's left edge is added.
                float left = GameScreenLeftFromPlace();
                float x = i < TabGameX.Length ? TabGameX[i] : TabGameX[TabGameX.Length - 1] + (i - TabGameX.Length + 1) * TabPitch;
                frame.Position = new Vector2((x + left) * scale, 0f);
                frame.Size = new Vector2(TabIconSize * scale, MathF.Min(Size.Y, 40f * scale));
            }
            if (_icons[i] is { } ic)
            {
                if (i == 0 && _labels[0] is { } lab)
                {
                    // The Item tab: the flask at the tab's own left, the word "Item" beside it.
                    // The icon is a child of the frame, so the frame's own two pixel border
                    // pushes it in: the offset takes that back out.
                    ic.Position = new Vector2(-2f * scale, 4f * scale);
                    ic.Size = new Vector2(TabIconSize * scale, TabIconSize * scale);
                    lab.Position = new Vector2(34f * scale, 6f * scale);
                    lab.Size = new Vector2(40f * scale, 24f * scale);
                }
                else
                {
                    // The frame's border would push the icon two pixels in, so the offset
                    // takes it back out and the icon sits where the retail draws it.
                    ic.Position = new Vector2(-2f * scale, 4f * scale);
                    ic.Size = new Vector2(TabIconSize * scale, TabIconSize * scale);
                }
            }
        }
    }
}
