// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Editor.Shell.UIEditor;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Tests;

/// <summary>A game started or stopped by another test loads its language, which draws every UI again: the test that counts the pictures runs alone.</summary>
[CollectionDefinition(nameof(CountsPictures), DisableParallelization = true)]
public sealed class CountsPictures;

[Collection(nameof(CountsPictures))]
public sealed class ShellUIEditorTests
{
    private static readonly UIValueRows Rows = new(_ => null, _ => "", _ => { });

    [Fact]
    public void TypedValuesParseAsTheInspectorShowsThem()
    {
        Assert.Equal(new Thickness(1, 2, 3, 4), Rows.Parse(typeof(Thickness), "1, 2, 3, 4"));
        Assert.Equal(new Thickness(5, 5, 5, 5), Rows.Parse(typeof(Thickness), "5"));
        Assert.Equal(new Vector2(0.5f, 1f), Rows.Parse(typeof(Vector2), "0.5, 1"));
        Assert.Equal(UIUnit.Parse("50%"), Rows.Parse(typeof(UIUnit), "50%"));
        Assert.Equal(3, Rows.Parse(typeof(int), "3"));
        Assert.Equal(UIUnit.Pixels(960), Rows.Parse(typeof(UIUnit), "1920/2"));
        Assert.Equal(UIUnit.Percent(25), Rows.Parse(typeof(UIUnit), "100/4%"));
        Assert.Equal(UIUnit.Auto, Rows.Parse(typeof(UIUnit), "auto"));
        Assert.Equal(new Vector2(0.25f, 3f), Rows.Parse(typeof(Vector2), "1/4, 1+2"));
    }

    [Fact]
    public void AValueThatDoesNotParseIsNull()
    {
        Assert.Null(Rows.Parse(typeof(Vector2), "1"));
        Assert.Null(Rows.Parse(typeof(float), "abc"));
        Assert.Null(Rows.Parse(typeof(UIUnit), "wide"));
    }

    [Fact]
    public void AnEmptyLimit_IsNoLimit()
    {
        var label = new UI.Widgets.Label();
        var limit = typeof(UIElement).GetProperty(nameof(UIElement.MaxWidth))!;
        var empty = UIValueRows.EmptyOf(limit.Name);
        Assert.Equal("", PropertyEditors.Format(label.MaxWidth, empty));
        foreach (var (typed, saved) in new[] { ("300", 300f), ("600/2", 300f), ("", float.PositiveInfinity), ("  ", float.PositiveInfinity) })
        {
            label.MaxWidth = 120f;
            Services.UIChanges.Set([label], limit, (float)PropertyEditors.Parse(typed, empty)!.Value);
            Assert.Equal(saved, ((UI.Widgets.Label)UILayoutSerializer.Load(UILayoutSerializer.Save(label), "test")).MaxWidth);
        }

        Assert.Null(PropertyEditors.Parse("wide", empty));
        Assert.Equal("300", PropertyEditors.Format(300, empty));
        Assert.Null(PropertyEditors.Parse("", UIValueRows.EmptyOf(nameof(UIElement.MinWidth)))); // an empty smallest size is a mistake as before
    }

    [Fact]
    public void ThePreview_IsCopiedOnlyAfterAChange()
    {
        var (preview, pace, now, copies) = (UISystem.Attach(new Scene(), new UIServices(Graphics.Text.Font.LoadDefault(), null, _ => [], null)), new CopyPace(TimeSpan.FromMilliseconds(200)), DateTime.UnixEpoch, 0);
        var context = preview.CreateContext();
        var label = context.Root.AddChild(new UI.Widgets.Label { Text = "Score" });
        using var device = new Graphics.Tests.FakeGraphicsDevice();
        using var renderer = new UIRenderer(device, new Graphics.Material(device.CreateShader(new Graphics.ShaderSource("ui", "", "")), Graphics.BlendMode.Alpha, "ui"));
        void Frames(int count)
        {
            for (var i = 0; i < count; i++, now += TimeSpan.FromMilliseconds(16))
            {
                context.Update(new InputState().ForUI, new Vector2(800f, 600f), 1f, 0.016f);
                pace.Note(preview.NeedsDraw);
                preview.Render(renderer, 800, 600);
                copies += pace.Take(now) ? 1 : 0;
            }
        }

        Frames(600); // ten seconds of nothing
        Assert.Equal(1, copies);
        label.Text = "Points";
        Frames(600);
        Assert.Equal(2, copies);
        pace.Soon(); // asked for
        Frames(1);
        Assert.Equal(3, copies);
        for (var i = 0; i < 100; i++)
        {
            label.Text = $"{i}";
            Frames(1);
        }

        Assert.InRange(copies, 9, 12); // a change every frame: five a second
    }
}
