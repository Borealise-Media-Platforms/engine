// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Borealise.Engine.UI.Tests;

/// <summary>What a layout file means: old files stay where they were, and a list keeps how it places its things.</summary>
public sealed class LayoutFileTests
{
    private static string OldLayouts()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "Borealise.Engine.UI.Tests", "OldLayouts");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("tests/Borealise.Engine.UI.Tests/OldLayouts");
    }

    private static string Places(string json, float width, float height)
    {
        using var ui = new UIHarness(width, height);
        var root = ui.Context.Root.AddChild(UILayoutSerializer.Load(json, "test"));
        ui.Frame();
        return string.Join('\n', root.Descendants().Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.GetType().Name} {e.Name}: {e.Bounds.X:0.#} {e.Bounds.Y:0.#} {e.Bounds.Width:0.#} {e.Bounds.Height:0.#}")));
    }

    /// <summary>
    /// Written by the editor of December 2026, with where everything was then. One row of Pieces has moved on purpose: a child at its smallest
    /// size kept the others from giving way, and the row stuck out.
    /// </summary>
    [Theory]
    [InlineData("PauseMenu")]
    [InlineData("Pause")]
    [InlineData("Hud")]
    [InlineData("Pieces")]
    public void AnOldLayout_StaysWhereItWas(string name)
    {
        var folder = OldLayouts();
        var json = File.ReadAllText(Path.Combine(folder, name + ".brlsui"));
        var now = string.Join("\n\n", new[] { (1280f, 720f), (412f, 915f) }.Select(s => Places(json, s.Item1, s.Item2))) + "\n";
        Assert.Equal(File.ReadAllText(Path.Combine(folder, name + ".txt")).ReplaceLineEndings("\n"), now);
        Assert.Equal(1, (int)JObject.Parse(UILayoutSerializer.Save(UILayoutSerializer.Load(json, name)))["schemaVersion"]!); // an older engine still reads it
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AList_IsSavedWithHowItPlacesItsThings(bool horizontal)
    {
        var list = new ScrollView { Name = "List", Width = 320, Height = 220, Horizontal = horizontal };
        (list.Content.Layout, list.Content.GridColumns, list.Content.Gap) = (LayoutMode.Grid, 3, 6f);
        for (var i = 0; i < 5; i++)
        {
            list.Content.AddChild(new Panel { Name = $"Item{i}", Width = 60, Height = 40 });
        }

        using var ui = new UIHarness();
        ui.Context.Root.AddChild(list);
        ui.Frame();
        var before = list.Content.Children.Select(c => c.Bounds).ToList();
        var json = UILayoutSerializer.Save(list);
        list.RemoveFromParent();
        var loaded = (ScrollView)ui.Context.Root.AddChild(UILayoutSerializer.Load(json, "test"));
        ui.Frame();
        Assert.Equal(before, loaded.Content.Children.Select(c => c.Bounds));
        Assert.Equal(json, UILayoutSerializer.Save(loaded));
        Assert.Equal(2, (int)JObject.Parse(json)["schemaVersion"]!); // an older engine says that it does not read it
    }

    [Fact]
    public void OnlyAListHasContent()
    {
        var wrong = Assert.Throws<Serialization.SerializationException>(() => UILayoutSerializer.Load("""{ "schemaVersion": 2, "root": { "type": "Panel", "content": { "gap": 6 } } }""", "test"));
        Assert.Contains("root.content", wrong.Message, StringComparison.Ordinal);
        wrong = Assert.Throws<Serialization.SerializationException>(() => UILayoutSerializer.Load("""{ "schemaVersion": 2, "root": { "type": "ScrollView", "content": { "gab": 6 } } }""", "test"));
        Assert.Contains("root.content.gab", wrong.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HowFarAListIsScrolled_IsNotPartOfTheLayout()
    {
        using var ui = new UIHarness();
        var list = ui.Context.Root.AddChild(new ScrollView { Width = 100, Height = 100 });
        list.Content.AddChild(new Panel { Height = 500 });
        ui.Frame();
        var before = UILayoutSerializer.Save(list);
        list.ScrollOffset = 120f;
        ui.Frame();
        Assert.Equal(120f, list.ScrollOffset);
        Assert.Equal(before, UILayoutSerializer.Save(list));
        Assert.DoesNotContain(UILayoutSerializer.EditableProperties(typeof(ScrollView)), p => p.Name == nameof(ScrollView.ScrollOffset));
        UILayoutSerializer.Load("""{ "schemaVersion": 1, "root": { "type": "ScrollView", "properties": { "scrollOffset": 120 } } }""", "test"); // old files may have it
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APercentageOfAListsEndlessSide_IsAsLongAsItsContent(bool horizontal)
    {
        using var ui = new UIHarness();
        var list = ui.Context.Root.AddChild(new ScrollView { Width = 200, Height = 200, Horizontal = horizontal });
        var part = list.Content.AddChild(new Panel());
        (part.Width, part.Height) = horizontal ? (UIUnit.Percent(50), UIUnit.Auto) : (UIUnit.Auto, UIUnit.Percent(50));
        part.AddChild(new Panel { Width = 30, Height = 30 });
        var after = list.Content.AddChild(new Panel { Width = 300, Height = 300 });
        ui.Frame();
        Assert.Equal(30f, horizontal ? part.Bounds.Width : part.Bounds.Height);
        Assert.Equal(30f, horizontal ? after.Bounds.X : after.Bounds.Y);
        Assert.Equal(330f, horizontal ? list.ContentWidth : list.ContentHeight);
    }

    [Fact]
    public void AGrowingElement_WhoseLeastIsMoreThanItsMost_HasTheLeast()
    {
        using var ui = new UIHarness();
        var row = ui.Context.Root.AddChild(new Panel { Layout = LayoutMode.Row, Width = 500, Height = 50 });
        var part = row.AddChild(new Panel { FlexGrow = 1f, MinWidth = 200, MaxWidth = 100 });
        ui.Frame();
        Assert.Equal(200f, part.Bounds.Width);
    }

    [Theory]
    [InlineData(Align.Stretch)]
    [InlineData(Align.Start)]
    public void EqualColumnsOfText_AreAsTallAsTheTextAtTheirWidth(Align align)
    {
        const string text = "Some words that have to go on over several lines when there is only half of the row for them";
        using var ui = new UIHarness();
        UIElement[] Columns(UIUnit width, float grow)
        {
            var row = ui.Context.Root.AddChild(new Panel { Layout = LayoutMode.Row, Width = 400, Gap = 20, AlignItems = align });
            for (var i = 0; i < 2; i++)
            {
                row.AddChild(new Label { Text = text, Wrap = true, Width = width, FlexGrow = grow, Margin = new Thickness(5, 0, 5, 0) });
            }

            ui.Frame();
            return [row, row.Children[0]];
        }

        var (typed, shared) = (Columns(180, 0f), Columns(0, 1f));
        Assert.Equal(180f, shared[1].Bounds.Width);
        Assert.Equal(typed[0].Bounds.Height, shared[0].Bounds.Height);
        Assert.Equal(typed[1].Bounds.Height, shared[1].Bounds.Height);
    }

    [Theory]
    [InlineData(412f, 915f)]
    [InlineData(915f, 412f)]
    [InlineData(240f, 320f)]
    public void AScreenDesignedForAComputer_FitsOnAPhone(float width, float height)
    {
        using var ui = new UIHarness(width, height);
        ui.Context.FitDesign(new Vector2(1920f, 1080f));
        ui.Frame();
        var (longer, shorter) = (Math.Max(ui.Context.Size.X, ui.Context.Size.Y), Math.Min(ui.Context.Size.X, ui.Context.Size.Y));
        Assert.True(longer >= 1919.9f && shorter >= 1079.9f, $"{ui.Context.Size}");
        ui.Context.FitDesign(default);
        Assert.Equal(1f / 2.2f, ui.Context.MinFit);
    }

    [Fact]
    public void ALargerStyleClass_MakesTheElementLarger()
    {
        using var ui = new UIHarness();
        var theme = UITheme.Dark;
        theme[".huge"] = new UIStyle { FontSize = 60f };
        ui.Context.Theme = theme;
        var column = ui.Context.Root.AddChild(new Panel { Layout = LayoutMode.Column, AlignItems = Align.Start });
        var (label, below) = (column.AddChild(new Label { Text = "Score" }), column.AddChild(new Label { Text = "below" }));
        ui.Frame();
        var (was, belowWas) = (label.Bounds, below.Bounds.Y);
        label.StyleClass = "huge";
        ui.Frame();
        Assert.True(label.Bounds.Height > was.Height && label.Bounds.Width > was.Width);
        Assert.True(below.Bounds.Y > belowWas);
    }

    [Theory]
    [InlineData(60f, false)]
    [InlineData(60f, true)]
    [InlineData(400f, false)]
    public void ALongButton_AlwaysShowsHowItsTextBegins(float width, bool glyph)
    {
        var text = "Rozpocznij grę od nowa";
        using var ui = new UIHarness();
        List<Graphics.SpriteVertex> Letters(float wide)
        {
            var button = ui.Context.Root.AddChild(new Button { Text = text, Width = wide, Height = 40, TextColor = new Color(1f, 0f, 1f, 1f), Glyph = glyph ? Icons.Play : null });
            ui.Frame();
            using var device = new Graphics.Tests.FakeGraphicsDevice();
            using var renderer = new UIRenderer(device, new Graphics.Material(device.CreateShader(new Graphics.ShaderSource("ui", "", "")), Graphics.BlendMode.Alpha, "ui"));
            var vertices = new List<Graphics.SpriteVertex>();
            var painter = new UIPainter(renderer.Atlas, 1f, vertices, [], new Rect(0, 0, 800, 600));
            button.Paint(painter, button.ResolveStyle());
            button.RemoveFromParent();
            return [.. vertices.Where(v => (v.Color & 0xFFFFFF) == 0xFF00FF)];
        }

        static Vector2 First(List<Graphics.SpriteVertex> letters) => letters[2].Position - letters[0].Position;
        var (whole, cut) = (Letters(800f), Letters(width));
        Assert.Equal(First(whole), First(cut)); // cut off, it would be narrower
        Assert.InRange(cut.Min(v => v.Position.X), 0f, width);
        Assert.InRange(cut.Max(v => v.Position.X), 0f, width);
        Assert.Equal(width < 200f, cut.Count < whole.Count);
    }
}
