// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Modules;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public sealed class LightShapesTests
{
    private static LightHandle Get(Component owner, LightGrip grip, int index = 0) => LightShapes.Of(owner.GameObject).Single(h => h.Grip == grip && h.Index == index);

    [Fact]
    public void ALight_IsDraggedByItsRadiusAndCone_AlsoTurnedAndScaled()
    {
        var thing = new Scene().CreateGameObject("Lamp");
        thing.Transform.Position = new Vector3(10f, 0f, 0f);
        thing.Transform.LocalScale = new Vector3(2f, 2f, 1f);
        thing.Transform.Rotation2D = 90f;
        var light = thing.AddComponent<Light2D>();
        (light.Kind, light.Radius, light.Angle) = (LightKind2D.Spot, 3f, 60f);
        Assert.True(Vector2.Distance(new Vector2(10f, 6f), Get(light, LightGrip.Radius).At) < 1e-3f);

        LightShapes.Drag(Get(light, LightGrip.Radius), new Vector2(10f, 8f));
        Assert.Equal(4f, light.Radius, 3);
        LightShapes.Drag(Get(light, LightGrip.Cone, 1), new Vector2(7f, 3f)); // 45 degrees off its direction
        Assert.Equal(90f, light.Angle, 2);
        Assert.DoesNotContain(LightShapes.Of(thing), h => h.Grip == LightGrip.Core);
        light.Core = 0.5f;
        LightShapes.Drag(Get(light, LightGrip.Core), new Vector2(10f, 2f));
        Assert.Equal(0.25f, light.Core, 3);
    }

    [Fact]
    public void AShadowShape_GetsCorners_MovesThem_AndKeepsThree()
    {
        var thing = new Scene().CreateGameObject("Rock");
        thing.Transform.Position = new Vector3(1f, 0f, 0f);
        var caster = thing.AddComponent<ShadowCaster2D>();
        Assert.Empty(LightShapes.Of(thing)); // its shape comes from elsewhere
        caster.Shape = ShadowShape2D.Own;
        var before = caster.Points;
        var held = LightShapes.Drag(Get(caster, LightGrip.Edge, 0), new Vector2(1f, -2f)); // the lower edge
        Assert.Equal((LightGrip.Corner, 1), (held.Grip, held.Index));
        Assert.Equal(5, caster.Points.Length);
        Assert.Equal(4, before.Length); // undo compares with what was
        LightShapes.Drag(held, new Vector2(1f, -3f));
        Assert.Equal(new Vector2(0f, -3f), caster.Points[1]);

        Assert.True(LightShapes.Remove(Get(caster, LightGrip.Corner, 1)));
        Assert.True(LightShapes.Remove(Get(caster, LightGrip.Corner, 0)));
        Assert.False(LightShapes.Remove(Get(caster, LightGrip.Corner, 0)));
        Assert.Equal(3, caster.Points.Length);
    }

    [Fact]
    public void TheMenuOffersThem_InTwoDProjects()
    {
        var registry = Build.EngineModuleSet.CreateRegistry(ProjectProfile.TwoD);
        Assert.True(HierarchyPanel.CanCreate(registry, HierarchyPanel.CreateRequirements["2D Light"]));
        Assert.True(HierarchyPanel.CanCreate(registry, HierarchyPanel.CreateRequirements["Create Minimap Camera"]));
        Assert.False(HierarchyPanel.CanCreate(Build.EngineModuleSet.CreateRegistry(ProjectProfile.ThreeD), HierarchyPanel.CreateRequirements["2D Light"]));
    }

    [Fact]
    public void ACameraPicture_GoesWhereATextureDoes()
    {
        var texture = MemberInspector.GetMembers(typeof(SpriteRenderer)).Single(m => m.Name == nameof(SpriteRenderer.Texture));
        Assert.True(texture.AcceptsAssetType(AssetTypes.CameraPicture) && texture.AcceptsAssetType(AssetTypes.Texture));
        Assert.False(texture.AcceptsAssetType(AssetTypes.Audio));
        var picture = MemberInspector.GetMembers(typeof(Camera)).Single(m => m.Name == nameof(Camera.Picture));
        Assert.False(picture.AcceptsAssetType(AssetTypes.Texture));
    }
}
