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
        /// <summary>The ARM and the Guardian mediums.</summary>
        Arms = 1,
        /// <summary>The secret garden and the side quests.</summary>
        Garden = 2,
        /// <summary>The save, the system settings and the extras.</summary>
        System = 3,
        /// <summary>The Filgaia world map.</summary>
        WorldMap = 4,
    }

    /// <summary>How many pages the retail camp menu has.</summary>
    public const int PageCount = 5;

    /// <summary>
    /// The inline UI icon each page's tab carries, read out of the disc and matched against
    /// the retail longplay's camp tab bar (WA3 part 2, t=3715 s).
    /// </summary>
    /// <remarks>
    /// The <c>Item</c> tab's icon is inline UI icon <b>36</b> -- the retail reads it at a fixed
    /// offset (\`addiu s7,v0,17408\` at <c>0x00226698</c>) -- and the longplay shows it as the
    /// flask.  The other four tabs are icon-only, and the longplay shows them as a golden wing,
    /// a green swirl, an orange bird and a blue field of stars; the wing, the bird and the stars
    /// are inline UI icons <b>41</b>, <b>149</b> and <b>277</b> by shape.  The green swirl's
    /// index is still open, so the Garden tab keeps a placeholder.
    /// </remarks>
    /// <summary>The inline UI icon each page's tab carries, in the retail's tab order.</summary>
    /// <remarks>
    /// The <c>Item</c> tab's own icon is a 32 by 32 **command** icon instead -- the retail reads
    /// it at <c>0x00301690 + 17408</c> (<c>addiu s7,v0,17408</c> at <c>0x00226698</c>), which is
    /// command icon 17, the flask the longplay shows.  The four icon-only tabs come from the
    /// executable's inline UI icon table at <c>0x0030B690</c> (the draw at <c>0x00228254</c> reads
    /// <c>0x0030B690 + n*480</c>), and the longplay shows them as a golden wing, a green swirl,
    /// an orange bird and a blue field of stars.
    /// </remarks>
    public static readonly int[] TabIconIndexes = [36, 41, 38, 149, 277];

    /// <summary>The camp <c>Item</c> tab's own icon: command icon 17, the flask.</summary>
    public const int ItemTabCommandIcon = 17;

    /// <summary>
    /// The inline UI icon indexes to show, for the capture harness; the retail's own tabs use
    /// <see cref="TabIconIndexes"/>, and the harness widens this so every candidate icon can
    /// be compared against the footage.
    /// </summary>
    public static int[]? CaptureIconIndexes { get; set; }

    /// <summary>The page each inline UI icon belongs to, matching the retail's tab order.</summary>
    private static readonly string[] TabIconNames = ["Item", "Arm", "Garden", "Mediums", "System"];


    private readonly TextureRect[] _icons = new TextureRect[CaptureCapacity];
    private readonly Panel[] _frames = new Panel[CaptureCapacity];

    /// <summary>The most tabs the capture harness can show at once.</summary>
    public const int CaptureCapacity = 32;

    /// <summary>True when the capture harness shows the 32 by 32 command icons instead.</summary>
    public static bool CaptureCommandIcons { get; set; }

    /// <summary>The camp menu's page the bar is showing.</summary>
    public int ActivePage { get; private set; }

    private RetailContent? _content;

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
    public void Build(RetailContent content, Color active, Color inactive)
    {
        _content = content;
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
            // The retail's camp tab icons are the executable's inline UI icons.
            int iconIndex = CaptureIconIndexes is { } cidx && i < cidx.Length
                ? cidx[i]
                : (i < TabIconIndexes.Length ? TabIconIndexes[i] : 0);
            if (CaptureCommandIcons)
            {
                // The camp Item tab's own icon is a 32 by 32 command icon (0x00301690).
                if (content.LoadCommandIcon(iconIndex) is { } texCmd) icon.Texture = texCmd;
            }
            else if (i == 0 && content.LoadCommandIcon(ItemTabCommandIcon) is { } texItem)
            {
                // The Item tab carries the command icon 17, the flask the longplay shows.
                icon.Texture = texItem;
            }
            else if (content.LoadInterfaceIcon(iconIndex) is { } tex) icon.Texture = tex;
            frame.AddChild(icon);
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

    /// <summary>Lays the five tabs out in a row, each 32 by 32 as the retail draws them.</summary>
    private void LayoutTabs()
    {
        if (Size.X <= 0f) return;
        int tabs = CaptureIconIndexes is { } ci ? ci.Length : PageCount;
        float slot = Size.X / tabs;
        for (int i = 0; i < tabs; i++)
        {
            if (_frames[i] is { } frame)
            {
                frame.Position = new Vector2(i * slot, 0f);
                frame.Size = new Vector2(slot, MathF.Min(Size.Y, 40f));
            }
            if (_icons[i] is { } ic)
            {
                ic.Position = new Vector2((slot - 32f) / 2f, 4f);
                ic.Size = new Vector2(32f, 32f);
            }
        }
    }
}
