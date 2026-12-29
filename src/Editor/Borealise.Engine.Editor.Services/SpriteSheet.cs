// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>A texture cut into equal cells, counted from the top-left corner (UI-free).</summary>
public readonly record struct SpriteSheet(int Width, int Height, int CellWidth, int CellHeight, int Margin = 0, int Spacing = 0)
{
    public int Columns => Math.Max(1, (Width - Margin + Spacing) / Math.Max(1, CellWidth + Spacing));

    public int Rows => Math.Max(1, (Height - Margin + Spacing) / Math.Max(1, CellHeight + Spacing));

    public Rect CellRect(int index) => new(Margin + (index % Columns * (CellWidth + Spacing)), Margin + (index / Columns * (CellHeight + Spacing)), CellWidth, CellHeight);

    /// <summary>The cell at a point of the texture; null outside, or in a rest at the edge too small for a cell.</summary>
    public int? CellAt(float x, float y)
    {
        var (column, row) = ((int)MathF.Floor((x - Margin) / Math.Max(1, CellWidth + Spacing)), (int)MathF.Floor((y - Margin) / Math.Max(1, CellHeight + Spacing)));
        return column >= 0 && column < Columns && row >= 0 && row < Rows && CellRect((row * Columns) + column).Contains(new Vector2(x, y)) ? (row * Columns) + column : null;
    }

    /// <summary>A strip of squares is cut into them; another texture into cells of 16, or taken whole when that does not fit.</summary>
    public static SpriteSheet Guess(int width, int height)
    {
        var (longer, shorter) = (Math.Max(width, height), Math.Max(1, Math.Min(width, height)));
        var (cellWidth, cellHeight) = longer > shorter && longer % shorter == 0 ? (shorter, shorter) : width % 16 == 0 && height % 16 == 0 ? (16, 16) : (width, height);
        return new SpriteSheet(width, height, cellWidth, cellHeight);
    }

    /// <summary>
    /// The grid that places of one size stand in, and the cell of each: an animation counts its frames by cells. Null when they have
    /// different sizes or stand in no grid.
    /// </summary>
    public static (SpriteSheet Sheet, int[] Cells)? Of(int width, int height, IReadOnlyList<Rect> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        static bool Whole(float value) => value >= 0f && value == MathF.Floor(value);
        if (places.Count == 0 || places[0] is not { Width: >= 1f, Height: >= 1f } first
            || places.Any(p => p.Width != first.Width || p.Height != first.Height || !Whole(p.X) || !Whole(p.Y)) || !Whole(first.Width) || !Whole(first.Height))
        {
            return null;
        }

        var (cellWidth, cellHeight) = ((int)first.Width, (int)first.Height);
        var least = (int)places.Min(p => MathF.Min(p.X, p.Y));
        for (var spacing = 0; spacing <= Math.Max(width, height); spacing++)
        {
            var (across, down) = (cellWidth + spacing, cellHeight + spacing);
            for (var margin = least; margin >= 0; margin--)
            {
                if (places.All(p => ((int)p.X - margin) % across == 0 && ((int)p.Y - margin) % down == 0))
                {
                    var sheet = new SpriteSheet(width, height, cellWidth, cellHeight, margin, spacing);
                    int[] cells = [.. places.Select(p => (((int)p.Y - margin) / down * sheet.Columns) + (((int)p.X - margin) / across))];
                    return places.Select((p, i) => sheet.CellRect(cells[i]) == p).All(same => same) ? (sheet, cells) : null; // one reaches out of the picture
                }

                if (margin < least - Math.Max(across, down))
                {
                    break; // a margin further out only repeats those looked at
                }
            }
        }

        return null;
    }

    /// <summary>A sprite animation of <paramref name="frames"/>, as its file's text.</summary>
    public string ClipJson(Guid texture, IReadOnlyList<int> frames, float frameRate = 10f)
    {
        ArgumentNullException.ThrowIfNull(frames);
        return new JObject
        {
            ["schemaVersion"] = SpriteAnimationClip.CurrentSchemaVersion,
            ["texture"] = new AssetRef(texture).ToString(),
            ["frameWidth"] = CellWidth,
            ["frameHeight"] = CellHeight,
            ["columns"] = Columns,
            ["margin"] = Margin,
            ["spacing"] = Spacing,
            ["frames"] = new JArray(frames),
            ["frameRate"] = frameRate,
            ["loop"] = true,
        }.ToString();
    }
}
