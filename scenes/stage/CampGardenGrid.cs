using System;
using Godot;
using Wol.Games.Wild3.Runtime;

namespace Wol.Games.Wild3.Scenes.Stage;

/// <summary>
/// The camp menu's GARDEN page: the **gardening menu** and the garden's **four by four grid**
/// of plots, as the retail draws them.
/// </summary>
/// <remarks>
/// <para>
/// The retail's Garden page is a window of its own -- the disc draws the garden's grid of
/// plots inside it (the loop at <c>0x00226C9C</c>..<c>0x00226DD4</c>) and not the party's
/// cards -- and the page's menu is the disc's own words: <c>Gardening</c>, <c>Sow</c>,
/// <c>Breeding</c>, <c>Harvest</c> and <c>Arcana</c>, read from the label table at
/// <c>0x002E408C</c>'s entries eleven to eighteen.
/// </para>
/// <para>
/// The grid is four columns and four rows: the disc's loop counts the rows with
/// <c>addiu s2,s2,20</c> at <c>0x00229EE4</c> and steps the columns by sixty-four
/// (<c>addiu s0,s0,64</c> at <c>0x00226DD4</c>), and it reads each plot's crop from the
/// table at <c>0x00664890</c>.
/// </para>
/// </remarks>
public sealed partial class CampGardenGrid : Control
{
    /// <summary>How many columns the retail's garden grid has.</summary>
    public const int Columns = 4;

    /// <summary>How many rows the retail's garden grid has.</summary>
    public const int Rows = 4;

    /// <summary>The grid's column pitch, in game pixels.</summary>
    public const int ColumnPitch = 64;

    /// <summary>The grid's row pitch, in game pixels.</summary>
    public const int RowPitch = 20;

    /// <summary>The grid's left edge in the 640 by 448 game screen.</summary>
    public const int GridLeft = 36;

    /// <summary>The grid's top edge in the 640 by 448 game screen.</summary>
    public const int GridTop = 90;

    private readonly Panel[] _plots = new Panel[Columns * Rows];
    private readonly Label[] _plotLabels = new Label[Columns * Rows];

    private RetailContent? _content;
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
            LayoutPlots();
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
            LayoutPlots();
        }
    }

    private float _gameLeft;

    /// <summary>Builds the grid's sixteen plots.</summary>
    public void Build(Font? font, RetailContent content)
    {
        _font = font;
        _content = content;
        for (int i = 0; i < Columns * Rows; i++)
        {
            var plot = new Panel { Name = $"GardenPlot{i}", MouseFilter = MouseFilterEnum.Ignore };
            plot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.62f, 0.55f, 0.36f, 0.55f),
                BorderColor = new Color(0.84f, 0.77f, 0.54f, 0.8f),
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
            });
            var label = new Label
            {
                Name = $"GardenPlotLabel{i}",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (font is not null)
            {
                label.AddThemeFontOverride("font", font);
                label.AddThemeFontSizeOverride("font_size", 12);
            }
            label.AddThemeColorOverride("font_color", new Color(52f / 255f, 27f / 255f, 0f));
            plot.AddChild(label);
            AddChild(plot);
            _plots[i] = plot;
            _plotLabels[i] = label;
        }
        LayoutPlots();
    }

    /// <summary>
    /// Fills the grid with the garden's plots, in the retail's own arrangement.
    /// </summary>
    /// <remarks>
    /// The disc counts the rows with a twenty pixel step and the columns with a sixty-four
    /// pixel one, and it reads the plot at the column and row it is on -- so the plot at
    /// column <c>c</c> and row <c>r</c> is the garden's plot <c>c * 4 + r</c>.
    /// </remarks>
    public void SetPlots()
    {
        if (_content is null) return;
        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Columns; c++)
            {
                int index = c * Rows + r;
                if (index >= _plotLabels.Length) continue;
                string text;
                if (index >= Wild3World.RetailGardenPlotCount)
                {
                    text = string.Empty;
                }
                else
                {
                    Wild3GardenPlotState state = _content.World.GetRetailGardenPlot(index);
                    if (state.CropIndex < 0)
                    {
                        text = string.Empty;
                    }
                    else
                    {
                        string crop = _content.Catalog is { } cat && state.CropIndex < cat.ItemNames.Count
                            ? cat.ItemNames[state.CropIndex]
                            : "?";
                        int stage = _content.World.GetRetailGardenPlotStage(index, _content.Executable);
                        text = stage >= 3 ? crop : $"{crop[..1]}";
                    }
                }
                _plotLabels[index].Text = text;
            }
        }
    }

    /// <summary>Lays the sixteen plots out in the retail's own geometry.</summary>
    private void LayoutPlots()
    {
        if (_gameScale <= 0.05f) return;
        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Columns; c++)
            {
                int index = c * Rows + r;
                if (index >= _plots.Length) continue;
                _plots[index].Position = new Vector2(
                    (_gameLeft + GridLeft + c * ColumnPitch) * _gameScale,
                    (GridTop + r * RowPitch) * _gameScale);
                _plots[index].Size = new Vector2(ColumnPitch * _gameScale, RowPitch * _gameScale);
            }
        }
    }
}
