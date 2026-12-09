// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using ImGuiNET;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using SysVector2 = System.Numerics.Vector2;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// Where the 3D Scene view draws its overlays (icons, bounds, gizmo axes, terrain nodes): screen pixels, y down, colours
/// packed as ImGui packs them (0xAABBGGRR). ImGui's draw list in the classic editor; under the shell a sprite batch into
/// the view's own target.
/// </summary>
internal abstract class OverlayCanvas
{
    public abstract void Line(SysVector2 from, SysVector2 to, uint color, float thickness);

    public abstract void Circle(SysVector2 center, float radius, uint color, float thickness);

    public abstract void CircleFilled(SysVector2 center, float radius, uint color);

    public abstract void RectFilled(SysVector2 min, SysVector2 max, uint color);

    /// <summary>An ImGui packed colour as the engine's.</summary>
    public static Color Unpack(uint color) =>
        new((color & 0xFF) / 255f, ((color >> 8) & 0xFF) / 255f, ((color >> 16) & 0xFF) / 255f, (color >> 24) / 255f);
}

/// <summary>The current ImGui window's draw list.</summary>
internal sealed class ImGuiOverlayCanvas(ImDrawListPtr list) : OverlayCanvas
{
    public override void Line(SysVector2 from, SysVector2 to, uint color, float thickness) => list.AddLine(from, to, color, thickness);

    public override void Circle(SysVector2 center, float radius, uint color, float thickness) => list.AddCircle(center, radius, color, 0, thickness);

    public override void CircleFilled(SysVector2 center, float radius, uint color) => list.AddCircleFilled(center, radius, color);

    public override void RectFilled(SysVector2 min, SysVector2 max, uint color) => list.AddRectFilled(min, max, color);
}

/// <summary>A sprite batch begun with a pixel camera over a view <paramref name="height"/> pixels tall (y up).</summary>
internal sealed class SpriteOverlayCanvas(SpriteBatch batch, float height) : OverlayCanvas
{
    private Vector2 At(SysVector2 p) => new(p.X, height - p.Y);

    public override void Line(SysVector2 from, SysVector2 to, uint color, float thickness) => batch.DrawLine(At(from), At(to), Unpack(color), thickness);

    public override void Circle(SysVector2 center, float radius, uint color, float thickness) => batch.DrawCircle(At(center), radius, Unpack(color), thickness);

    // A ring as thick as the radius covers the disc.
    public override void CircleFilled(SysVector2 center, float radius, uint color) => batch.DrawCircle(At(center), radius * 0.5f, Unpack(color), radius, segments: 20);

    public override void RectFilled(SysVector2 min, SysVector2 max, uint color) =>
        batch.FillRectangle(Rect.FromMinMax(At(new SysVector2(min.X, max.Y)), At(new SysVector2(max.X, min.Y))), Unpack(color));
}
