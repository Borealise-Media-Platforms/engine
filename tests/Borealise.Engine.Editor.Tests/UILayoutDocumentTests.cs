// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Tests;

public sealed class UILayoutDocumentTests : IDisposable
{
    private static readonly AssetRef FontAsset = new(Guid.Parse("e2000000-0000-4000-8000-000000000001"));
    private readonly string _root = Directory.CreateTempSubdirectory("brls-uidoc-").FullName;
    private readonly Font _font = Font.LoadDefault();

    public void Dispose()
    {
        _font.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private UILayoutDocument Create()
    {
        var path = Path.Combine(_root, "Menu.brlsui");
        UILayoutDocument.CreateNew(path);
        return new UILayoutDocument(path, asset => asset == FontAsset ? _font : null);
    }

    [Fact]
    public void StructuralEdits_UndoRedo_AndSave()
    {
        var document = Create();
        Assert.False(document.IsDirty);
        var button = (Button)document.Add("Button");
        Assert.Equal("Button", button.Text); // visible at once
        document.Commit();
        document.Selected = document.Root; // add next to the button, not into it
        var scroll = (ScrollView)document.Add("ScrollView");
        var label = document.Add("Label"); // into the selected scroll view's content
        Assert.Same(scroll.Content, label.Parent);
        document.Commit();
        Assert.True(document.IsDirty);

        document.Selected = button;
        Assert.True(document.Move(1));
        Assert.Same(button, document.Root.Children[1]);
        var copy = document.Duplicate()!;
        Assert.Equal(3, document.Root.Children.Count);
        Assert.Same(copy, document.Selected);
        Assert.True(document.Delete());
        Assert.Same(document.Root, document.Selected);
        document.Selected = document.Root;
        Assert.False(document.Delete()); // never the root
        document.Commit();

        document.Undo(); // the duplicate and its deletion were one step: back to before the move
        Assert.IsType<Button>(document.Root.Children[0]);
        document.Undo();
        Assert.Single(document.Root.Children);
        document.Redo();
        Assert.Equal(2, document.Root.Children.Count);
        Assert.Single(UILayoutDocument.EditableChildren(document.Root.Children[1]));

        document.Save();
        Assert.False(document.IsDirty);
        var reopened = new UILayoutDocument(document.FullPath, _ => null);
        Assert.Equal(document.Serialize(), reopened.Serialize());
    }

    [Fact]
    public void EveryPiece_IsSavedAndLoadedAsItWas()
    {
        foreach (var piece in UIPieces.All)
        {
            var document = Create();
            var added = document.Add(piece);
            Assert.Same(added, document.Selected);
            Assert.Same(document.Root, added.Parent);
            Assert.Equal(piece.IsScreen, added.Width == UIUnit.Percent(100f) && added.Height == UIUnit.Percent(100f));
            document.Save();
            Assert.Equal(document.Serialize(), new UILayoutDocument(document.FullPath, _ => null).Serialize());
            document.Undo();
            Assert.Empty(document.Root.Children); // one step
        }
    }

    [Fact]
    public void Copies_GoIntoAnotherLayout_WithTheirChildrenAndNamesOfTheirOwn()
    {
        var from = Create();
        var window = from.Add("Panel");
        window.Name = "Window";
        var play = (Button)from.Add("Button");
        (play.Name, play.Text) = ("Play", "Go");
        Assert.True(from.SetFont(play, FontAsset));
        from.Selected = window;
        from.Toggle(play); // inside the window, so it comes along once
        var clip = from.Copy()!;
        Assert.Single(clip.Parts);

        var path = Path.Combine(_root, "Other.brlsui");
        UILayoutDocument.CreateNew(path);
        var to = new UILayoutDocument(path, asset => asset == FontAsset ? _font : null);
        Assert.Null(to.Copy()); // never the root
        var first = Assert.Single(to.Paste(clip));
        var second = Assert.Single(to.Paste(clip)); // beside the first, not into it
        Assert.Equal([first, second], to.Root.Children);
        Assert.Equal(("Window", "Play", "Window2", "Play2"), (first.Name, first.Children[0].Name, second.Name, second.Children[0].Name));
        Assert.Equal("Go", ((Button)second.Children[0]).Text);
        Assert.Equal(FontAsset, to.FontOf(second.Children[0]));
        Assert.NotEqual(first.Left, second.Left); // seen beside each other
        to.Selected = first;
        Assert.Same(first, Assert.Single(to.Paste(clip, inside: true)).Parent);
        to.Commit();
        to.Undo();
        Assert.Empty(to.Root.Children);
        to.Redo();
        to.Save();
        Assert.Equal(to.Serialize(), new UILayoutDocument(path, asset => asset == FontAsset ? _font : null).Serialize());
    }

    [Fact]
    public void SeveralElements_AreCutAndDuplicatedTogether_AndStaySelectedOverAnUndo()
    {
        var document = Create();
        UIElement Named(string name)
        {
            document.Selected = document.Root;
            var made = document.Add("Label");
            made.Name = name;
            return made;
        }

        var (a, b, c) = (Named("A"), Named("B"), Named("C9"));
        document.Select([c, a, document.Root]);
        Assert.Equal([c, a], document.Selection);
        Assert.Equal([a, c], document.SelectedParts);
        document.Duplicate();
        Assert.Equal(["A", "A2", "B", "C9", "C10"], document.Root.Children.Select(e => e.Name));
        Assert.Equal(["A2", "C10"], document.Selection.Select(e => e.Name));
        document.Commit();
        Assert.Equal(2, document.Cut()!.Parts.Count);
        Assert.Equal([a, b, c], document.Root.Children);
        document.Commit();
        document.Select([a, b]);
        a.Visible = false;
        document.Commit();
        document.Undo();
        Assert.Equal(["A", "B"], document.Selection.Select(e => e.Name));
    }

    [Fact]
    public void AChangeForSeveralElements_KeepsWhatIsTheirOwn()
    {
        var (button, label, list) = (new Button { Margin = new Thickness(1, 2, 3, 4) }, new Label { Margin = new Thickness(5, 6, 7, 8) }, new Dropdown());
        Assert.Equal(typeof(Label), UIChanges.CommonType([label, new Label()]));
        Assert.True(UIChanges.CommonType([button, label]).IsAssignableFrom(typeof(Label)));
        var margin = typeof(UIElement).GetProperty(nameof(UIElement.Margin))!;
        Assert.True(UIChanges.Differs([button, label], margin, 1));
        UIChanges.Set([button, label], margin, new Thickness(1, 20, 3, 4));
        Assert.Equal(new Thickness(5, 20, 7, 8), label.Margin);
        Assert.False(UIChanges.Differs([button, label], margin, 1));
        Assert.True(UIChanges.Differs([button, label], margin, 0));
        UIChanges.Set([button, label], margin, button.Margin, 0); // typed over the dash, the same as the first one has
        Assert.Equal(new Thickness(1, 20, 7, 8), label.Margin);

        var other = new Dropdown();
        UIChanges.Set([list, other], typeof(Dropdown).GetProperty(nameof(Dropdown.Options))!, new List<string> { "Easy", "Hard" }); // it has no setter
        Assert.Equal(["Easy", "Hard"], other.Options);
        Assert.NotSame(list.Options, other.Options);
    }

    [Fact]
    public void AnElement_MovesIntoAnother_ButNotIntoItself()
    {
        var document = Create();
        var window = document.Add(UIPieces.All.Single(p => p.Name == "Window"));
        document.Selected = document.Root;
        var button = document.Add("Button");
        Assert.False(document.MoveInto(window, window, 0));
        Assert.False(document.MoveInto(window, button, 0)); // a button holds nothing
        Assert.False(document.MoveInto(document.Root, window, 0));
        Assert.True(document.MoveInto(button, window, 0));
        Assert.Equal([button, window.Children[1]], window.Children);
        Assert.False(document.MoveInto(window, window.Children[1], 0));
        Assert.False(document.MoveInto(button, window, 1)); // it is there
        Assert.True(document.MoveInto(button, window, 2));
        Assert.Same(button, window.Children[1]);
        Assert.True(document.Add(UIPieces.All.Single(p => p.Name == "Button")).Width.IsAuto); // as wide as the window
        document.Delete();
        Assert.True(document.MoveInto(button, document.Root, 0));
        Assert.Equal([button, window], document.Root.Children);
    }

    [Fact]
    public void PropertyStyleAndFontEdits_AreSaved()
    {
        var document = Create();
        var label = (Label)document.Add("Label");
        UILayoutDocument.SetProperty(label, typeof(Label).GetProperty(nameof(Label.Text))!, "Zażółć");
        UILayoutDocument.SetStyle(label, label.Style, typeof(UIStyle).GetProperty(nameof(UIStyle.FontSize))!, 30f);
        Assert.True(document.SetFont(label, FontAsset));
        Assert.False(document.SetFont(label, new AssetRef(Guid.NewGuid()))); // not a loadable font: unchanged
        Assert.Equal(FontAsset, document.FontOf(label));
        document.Save();

        var json = File.ReadAllText(document.FullPath);
        Assert.Contains("\"font\": \"asset:e2000000-0000-4000-8000-000000000001\"", json, StringComparison.Ordinal);
        var loaded = new UILayoutDocument(document.FullPath, asset => asset == FontAsset ? _font : null);
        var copy = (Label)loaded.Root.Children[0];
        Assert.Equal(("Zażółć", 30f), (copy.Text, copy.Style.FontSize));
        Assert.Same(_font, copy.Style.Font);
    }

    [Fact]
    public void ALayoutWhoseFontIsGone_StillOpens_AndKeepsWhatItAskedFor()
    {
        var document = Create();
        document.SetFont(document.Add("Label"), FontAsset);
        document.Save();
        var before = File.ReadAllText(document.FullPath);

        var opened = new UILayoutDocument(document.FullPath, _ => null); // the font file was deleted
        var label = opened.Root.Children[0];
        Assert.Null(opened.FontOf(label));
        Assert.Equal("asset:e2000000-0000-4000-8000-000000000001", label.MissingFont);
        opened.Save();
        Assert.Equal(before, File.ReadAllText(document.FullPath)); // it comes back with the font

        opened.SetFont(label, null);
        Assert.DoesNotContain("font", opened.Serialize(), StringComparison.Ordinal);
    }

    [Fact]
    public void ElementAt_PicksTheDeepestStoredElement()
    {
        var document = Create();
        var card = document.Add("Panel");
        card.Width = 200;
        card.Height = 100;
        var button = document.Add("Button");
        using var ui = new UIContext(_font);
        ui.Root.AddChild(document.Root);
        ui.Update(new InputState().ForUI, new Vector2(800, 600), 1f, 0.016f);

        var center = new Vector2(button.Bounds.X + 2, button.Bounds.Y + 2);
        Assert.Same(button, document.ElementAt(center));
        Assert.Same(document.Root, document.ElementAt(new Vector2(1, 1)));
    }

    [Fact]
    public void EveryPiece_IsInTheGameWhereTheEditorShowsIt()
    {
        foreach (var piece in UIPieces.All)
        {
            var document = Create();
            document.Add(piece);
            SamePlacesInTheGame(document);
        }
    }

    [Fact]
    public void WhatWasFreedInAList_IsFreeInTheGame()
    {
        var document = Create();
        var list = (ScrollView)document.Add(UIPieces.All.Single(p => p.Name == "List"));
        Show(document.Root);
        var second = list.Content.Children[1];
        var was = second.Bounds;
        UIPlacement.FreeChildren(second.Parent!);
        Show(document.Root);
        Assert.Equal(was, second.Bounds);
        UIPlacement.SetRect(second, new Rect(was.X + 40f, was.Y + 70f, 100f, 30f));
        SamePlacesInTheGame(document);
        document.Commit();
        document.Undo();
        document.Redo();
        Assert.Equal(LayoutMode.Absolute, ((ScrollView)document.Root.Children[0]).Content.Layout);
    }

    /// <summary>Lays it out as a screen does: texts have a font there.</summary>
    private void Show(UIElement root)
    {
        using var ui = new UIContext(_font);
        ui.Root.AddChild(root);
        ui.Update(new InputState().ForUI, new Vector2(1280f, 720f), 1f, 0.016f);
        root.RemoveFromParent();
    }

    private void SamePlacesInTheGame(UILayoutDocument document)
    {
        Show(document.Root);
        document.Save();
        var game = UILayoutSerializer.Load(File.ReadAllText(document.FullPath), "game");
        Show(game);
        Assert.Equal(document.Root.Descendants().Select(e => (e.Name, e.Bounds)), game.Descendants().Select(e => (e.Name, e.Bounds)));
    }

    [Fact]
    public void AClick_TakesWhatIsSeenThere()
    {
        var document = Create();
        UIElement Box(UIElement into, string name, float x, float y, float width, float height)
        {
            var box = into.AddChild(new Panel { Name = name, Left = x, Top = y, Width = width, Height = height });
            return box;
        }

        var (above, below) = (Box(document.Root, "Above", 0f, 0f, 100f, 100f), Box(document.Root, "Below", 50f, 50f, 100f, 100f));
        above.ZIndex = 1;
        var outside = Box(below, "Outside", 150f, 0f, 50f, 50f); // beside its parent
        var window = Box(document.Root, "Clips", 400f, 0f, 100f, 100f);
        window.Overflow = Overflow.Clip;
        Box(window, "Cut", 50f, 0f, 100f, 100f);
        Arrange(document);
        Assert.Same(above, document.ElementAt(new Vector2(75f, 75f)));
        Assert.Same(below, document.ElementAt(new Vector2(125f, 125f)));
        Assert.Same(outside, document.ElementAt(new Vector2(225f, 75f)));
        Assert.Equal("Cut", document.ElementAt(new Vector2(475f, 50f))!.Name);
        Assert.Same(document.Root, document.ElementAt(new Vector2(525f, 50f))); // the part nobody sees
        outside.Visible = false;
        Assert.Same(document.Root, document.ElementAt(new Vector2(225f, 75f)));
    }

    [Fact]
    public void TheShowcasePauseMenu_IsAValidLayout()
    {
        var path = Path.Combine(Build.EngineLocation.FindRoot(), "samples", "UIShowcase", "Assets", "UI", "PauseMenu.brlsui");
        var document = new UILayoutDocument(path, _ => _font);
        var actions = document.Root.Descendants().Select(e => e.Action).OfType<string>().ToList();
        Assert.Equal(["resume", "quit"], actions);
    }

    [Fact]
    public void DataBindings_ParseFromLines_RejectUnknownProperties_AndRoundTrip()
    {
        var label = new Label();
        Assert.Null(UILayoutDocument.SetBindings(label, "text = score" + Environment.NewLine + " visible=showScore "));
        Assert.Equal("score", label.DataBindings["Text"]);
        Assert.Equal("showScore", label.DataBindings["Visible"]);
        Assert.Equal("text = score\nvisible = showScore", UILayoutDocument.BindingsText(label));

        Assert.NotNull(UILayoutDocument.SetBindings(label, "nope = x"));
        Assert.NotNull(UILayoutDocument.SetBindings(label, "text ="));
        Assert.Equal(2, label.DataBindings.Count); // a wrong line changes nothing

        var loaded = UILayoutSerializer.Load(UILayoutSerializer.Save(label), "test");
        Assert.Equal("showScore", loaded.DataBindings["Visible"]);
    }

    private static void Arrange(UILayoutDocument document, float width = 1280f, float height = 720f) => LayoutEngine.Layout(document.Root, new Rect(0f, 0f, width, height));

    private static Rect Rounded(UIElement element) => new(MathF.Round(element.Bounds.X), MathF.Round(element.Bounds.Y), MathF.Round(element.Bounds.Width), MathF.Round(element.Bounds.Height));

    [Fact]
    public void AnElementGoesWhereItIsDragged_WhateverItsAnchor()
    {
        var document = Create();
        var panel = document.Add("Panel");
        foreach (var anchor in new[] { Vector2.Zero, new Vector2(0.5f, 0.5f), Vector2.One, new Vector2(1f, 0f) })
        {
            Arrange(document);
            UIPlacement.SetAnchor(panel, anchor, keepPlace: true);
            var to = new Rect(100f, 40f, 260f, 90f);
            UIPlacement.SetRect(panel, to);
            Arrange(document);
            Assert.Equal(to, Rounded(panel));
        }

        Arrange(document, 1920f, 1080f);
        Assert.Equal(1920f - (1280f - 360f), Rounded(panel).X + 260f); // tied to the top right: as far from the right edge as before
        Assert.Equal(40f, Rounded(panel).Y);
    }

    [Fact]
    public void ACorner_IsOneClick_AndABarFillsTheTop()
    {
        var document = Create();
        var panel = document.Add("Panel");
        Arrange(document);
        UIPlacement.SetAnchor(panel, new Vector2(1f, 0f), keepPlace: false);
        Arrange(document);
        Assert.Equal(new Rect(1280f - 320f - UIPlacement.EdgeGap, UIPlacement.EdgeGap, 320f, 200f), Rounded(panel));

        UIPlacement.Stretch(panel, wide: true, tall: false, keepPlace: false);
        Arrange(document, 800f, 600f);
        Assert.Equal(new Rect(0f, UIPlacement.EdgeGap, 800f, 200f), Rounded(panel));

        UIPlacement.SetAnchor(panel, new Vector2(0.5f, 0.5f), keepPlace: false); // no longer as wide as the screen
        Arrange(document, 1280f, 720f);
        Assert.Equal(new Rect(240f, 260f, 800f, 200f), Rounded(panel));
    }

    [Fact]
    public void ABar_HoldsBothEdges_AndIsPulledByOne()
    {
        var document = Create();
        var bar = document.Add("Panel");
        Arrange(document);
        UIPlacement.Stretch(bar, wide: true, tall: false, keepPlace: false);
        UIPlacement.Stretch(bar, wide: true, tall: false, keepPlace: false); // the second click leaves a gap
        Arrange(document);
        Assert.Equal((16f, 1248f), (bar.Bounds.X, bar.Bounds.Width));
        Arrange(document, 412f, 915f);
        Assert.Equal((16f, 380f), (bar.Bounds.X, bar.Bounds.Width));

        Arrange(document);
        var was = bar.Bounds;
        UIPlacement.SetRect(bar, UIPlacement.Pull(was, 100f, 0f, UIEdges.Left));
        Assert.Equal((UIUnit.Pixels(116f), UIUnit.Pixels(16f), UIUnit.Auto), (bar.Left, bar.Right, bar.Width)); // only the pulled one
        Arrange(document);
        UIPlacement.SetRect(bar, new Rect(bar.Bounds.X - 50f, bar.Bounds.Y, bar.Bounds.Width, bar.Bounds.Height));
        Assert.Equal((UIUnit.Pixels(66f), UIUnit.Pixels(66f)), (bar.Left, bar.Right)); // moved whole

        (bar.Left, bar.Right, bar.MaxWidth) = (16f, 16f, 720f);
        Arrange(document);
        Assert.Equal((280f, 720f), (bar.Bounds.X, bar.Bounds.Width));
        UIPlacement.SetRect(bar, new Rect(290f, bar.Bounds.Y, 720f, bar.Bounds.Height));
        Arrange(document);
        Assert.Equal((290f, 720f), (bar.Bounds.X, bar.Bounds.Width)); // and it still holds the edges of a phone
        Assert.Equal((UIUnit.Pixels(26f), UIUnit.Pixels(6f)), (bar.Left, bar.Right));

        UIPlacement.SetAnchor(bar, new Vector2(1f, 1f), keepPlace: true);
        Arrange(document);
        Assert.Equal((290f, 720f), (bar.Bounds.X, bar.Bounds.Width));
        Assert.Equal((UIUnit.Auto, UIUnit.Auto), (bar.Right, bar.Bottom));
    }

    [Fact]
    public void ADroppedPicture_IsANewImage_OrTakesThePlaceOfTheOneThere()
    {
        var document = Create();
        var (first, second) = (new AssetRef(Guid.NewGuid()), new AssetRef(Guid.NewGuid()));
        Arrange(document);
        var image = Assert.IsType<UI.Widgets.Image>(document.AddPicture(first, "Coin", new Vector2(100f, 80f)));
        (image.Width, image.Height) = (40f, 40f);
        Arrange(document);
        Assert.Equal((first, "Coin", new Rect(80f, 60f, 40f, 40f)), (image.Asset, image.Name, Rounded(image)));
        Assert.Same(image, document.AddPicture(second, "Other", new Vector2(100f, 80f)));
        Assert.Equal((second, "Coin"), (image.Asset, image.Name));

        var frame = document.AddAt("Panel", new Vector2(700f, 400f));
        Arrange(document);
        Assert.Same(frame, document.AddPicture(first, "In", new Vector2(700f, 400f)).Parent); // a plain panel holds it
        frame.ClearChildren();
        frame.BackgroundAsset = first;
        Assert.Same(frame, document.AddPicture(second, "Behind", new Vector2(700f, 400f)));
        Assert.Equal(second, frame.BackgroundAsset);
    }

    [Fact]
    public void HowWideItIs_IsOneChoice()
    {
        var document = Create();
        var row = document.Add("Panel");
        (row.Layout, row.Width) = (LayoutMode.Row, 600f);
        var (a, b) = (row.AddChild(new UI.Widgets.Button { Text = "OK", Font = _font }), row.AddChild(new UI.Widgets.Button { Text = "Restore the default settings", Font = _font }));
        Arrange(document);
        Assert.Equal([UISizing.Pixels, UISizing.Percent, UISizing.FitsContent, UISizing.RestOfSpace, UISizing.EqualParts], UISizes.Choices(a, width: true));
        Assert.DoesNotContain(UISizing.EqualParts, UISizes.Choices(a, width: false));
        UISizes.Set(a, width: true, UISizing.EqualParts);
        UISizes.Set(b, width: true, UISizing.EqualParts);
        Arrange(document);
        Assert.Equal(a.Bounds.Width, b.Bounds.Width);
        var wide = a.Bounds.Width;
        foreach (var sizing in new[] { UISizing.Pixels, UISizing.RestOfSpace, UISizing.Percent, UISizing.EqualParts, UISizing.FitsContent })
        {
            UISizes.Set(a, width: true, sizing);
            Assert.Equal(sizing, UISizes.Of(a, width: true));
        }

        UISizes.Set(b, width: true, UISizing.Pixels);
        Assert.Equal((UIUnit.Pixels(MathF.Round(wide)), 0f), (b.Width, b.FlexGrow));

        UISizes.Set(row, width: true, UISizing.BetweenEdges);
        Arrange(document);
        Assert.Equal((UISizing.BetweenEdges, 600f), (UISizes.Of(row, width: true), row.Bounds.Width));
        UISizes.SetLength(row, width: true, UIUnit.Percent(50f));
        Arrange(document);
        Assert.Equal((UISizing.Percent, 640f, 340f), (UISizes.Of(row, width: true), row.Bounds.Width, row.Bounds.X)); // its left edge stays
    }

    [Fact]
    public void AColumnsChildren_ChangeOrder_OrBecomeFreeWhereTheyAre()
    {
        var document = Create();
        var column = document.Add("Panel");
        column.Layout = LayoutMode.Column;
        var first = document.Add("Button");
        var second = document.Add("Button"); // next to the first, not inside it
        Assert.True(document.SetFont(first, FontAsset) && document.SetFont(second, FontAsset));
        Assert.Same(column, second.Parent);
        Arrange(document);
        Assert.False(UIPlacement.IsFree(second));
        Assert.Equal(0, UIPlacement.IndexAt(column, [second], new Vector2(column.Bounds.X, column.Bounds.Y)));
        Assert.True(document.MoveTo(0));
        Assert.False(document.MoveTo(0));
        Assert.Equal([second, first], column.Children);

        Arrange(document);
        var (one, other) = (Rounded(first), Rounded(second));
        UIPlacement.FreeChildren(column);
        Arrange(document);
        Assert.Equal((one, other), (Rounded(first), Rounded(second)));
        Assert.True(UIPlacement.IsFree(first));
    }

    [Fact]
    public void Edges_MeetTheirNeighbours_AndOnlyThePulledOneMoves()
    {
        var other = new Rect(100f, 100f, 50f, 50f);
        var (moved, x, y) = UIPlacement.Snap(new Rect(153f, 300f, 20f, 20f), [other], 5f);
        Assert.Equal((new Rect(150f, 300f, 20f, 20f), 150f, null), (moved, x, y));
        var (pulled, _, line) = UIPlacement.Snap(new Rect(100f, 0f, 50f, 97f), [other], 5f, UIEdges.Bottom);
        Assert.Equal((new Rect(100f, 0f, 50f, 100f), 100f), (pulled, line));
        Assert.Equal(1f, UIPlacement.Pull(other, 500f, 0f, UIEdges.Left).Width); // not inside out
    }

    [Fact]
    public void SeveralAreSelected_AndDeletedInOneStep_AndADragCanBeGivenUp()
    {
        var document = Create();
        Arrange(document);
        var (a, b) = (document.AddAt("Button", new Vector2(200f, 200f)), document.AddAt("Button", new Vector2(600f, 200f)));
        Assert.True(document.SetFont(a, FontAsset) && document.SetFont(b, FontAsset));
        document.Commit();
        document.Toggle(a);
        Assert.Equal([b, a], document.Selection);
        document.Toggle(b);
        Assert.Equal([a], document.Selection);
        document.Toggle(b);
        Arrange(document);
        UIPlacement.SetRect(a, new Rect(0f, 0f, 90f, 40f));
        document.Revert();
        Assert.Equal((200f, Vector2.Zero), (document.Root.Children[0].Left.Value, a.Anchor)); // tied to the corner it was dropped near
        document.Selected = document.Root.Children[0];
        document.Toggle(document.Root.Children[1]);
        Assert.True(document.Delete());
        Assert.Empty(document.Root.Children);
        document.Commit();
        document.Undo();
        Assert.Equal(2, document.Root.Children.Count);
    }
}
