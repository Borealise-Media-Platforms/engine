// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Build.ArtImport;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public sealed class PrefabLinkTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-prefab-").FullName;
    private readonly EditorSession _session;

    public PrefabLinkTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        foreach (var name in new[] { "Main", "Other" })
        {
            File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", $"{name}.brls"), $$"""{ "schemaVersion": 2, "name": "{{name}}", "gameObjects": [] }""");
        }

        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls" }""");
        _session = new EditorSession(GameProject.Load(_root), Build.EngineModuleSet.CreateRegistry());
        _session.OpenScene("Scenes/Main.brls");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private GameObject Named(string name) => _session.Scene.Find(name)!;

    private GameObject Slime()
    {
        var slime = _session.Scene.CreateGameObject("Slime");
        slime.AddComponent<SpriteRenderer>().SortingOrder = 1;
        slime.AddComponent<Camera>();
        _session.Scene.CreateGameObject("Eye", slime.Transform).AddComponent<SpriteRenderer>();
        _session.CreatePrefab(slime, "Prefabs/Slime.brlsprefab");
        return slime;
    }

    private GameObject Copy(GameObject of, string name, float x)
    {
        var copy = _session.Scene.Instantiate(of.Prefab);
        (copy.Name, copy.Prefab) = (name, of.Prefab);
        copy.Transform.Position = new Vector3(x, 0f, 0f);
        return copy;
    }

    [Fact]
    public void AGroupMadeOfThePrefab_ComesToItsCopies()
    {
        var slime = Slime();
        Copy(slime, "Plain", 5f);
        slime.IsGroup = true;
        PrefabLinks.Apply(_session, slime);
        Assert.True(Named("Plain").IsGroup);
        Named("Plain").IsGroup = false; // this copy's own wish
        PrefabLinks.Apply(_session, Named("Slime"));
        Assert.False(Named("Plain").IsGroup);
    }

    [Fact]
    public void Applying_ChangesTheOtherCopies_AndLeavesWhatWasChangedOnThem()
    {
        var slime = Slime();
        var (plain, own) = (Copy(slime, "Plain", 5f), Copy(slime, "Own", 9f));
        own.GetComponent<SpriteRenderer>()!.SortingOrder = 77;
        _session.Scene.CreateGameObject("Hat", own.Transform);
        var kept = plain.Id;
        _session.SaveScene("Scenes/Other.brls"); // the same copies in a scene that is not open
        _session.SaveScene("Scenes/Main.brls");

        slime.GetComponent<SpriteRenderer>()!.SortingOrder = 5;
        slime.GetComponent<SpriteRenderer>()!.FlipX = true;
        slime.Transform.Position = new Vector3(-3f, 0f, 0f);
        slime.Transform.Find("Eye")!.LocalPosition = new Vector3(0f, 2f, 0f);
        _session.Scene.CreateGameObject("Mouth", slime.Transform).AddComponent<SpriteRenderer>();
        _session.Edited("Edit");
        var (copies, files) = PrefabLinks.Apply(_session, slime);
        Assert.Equal((5, 1), (copies, files)); // two here, three in the other scene

        void Check()
        {
            var (p, o) = (Named("Plain"), Named("Own"));
            Assert.Equal((5, true, 5f), (p.GetComponent<SpriteRenderer>()!.SortingOrder, p.GetComponent<SpriteRenderer>()!.FlipX, p.Transform.Position.X));
            Assert.Equal((77, true, 9f), (o.GetComponent<SpriteRenderer>()!.SortingOrder, o.GetComponent<SpriteRenderer>()!.FlipX, o.Transform.Position.X));
            Assert.Equal(["Eye", "Mouth"], p.Transform.Children.Select(c => c.GameObject.Name));
            Assert.Equal(["Eye", "Mouth", "Hat"], o.Transform.Children.Select(c => c.GameObject.Name));
            Assert.Equal(2f, p.Transform.Find("Eye")!.LocalPosition.Y);
            Assert.Equal(_session.Scene.GameObjects.Count, _session.Scene.GameObjects.Select(g => g.Id).Distinct().Count());
        }

        Check();
        Assert.Equal(kept, Named("Plain").Id);
        _session.History.Undo();
        Assert.Equal(1, Named("Plain").GetComponent<SpriteRenderer>()!.SortingOrder);
        _session.History.Redo(); // the undo took it back in the other scene's file as well
        _session.OpenScene("Scenes/Other.brls");
        Check();
    }

    [Fact]
    public void UndoingAnApply_PutsThePrefabAndOtherScenesBackToo()
    {
        var slime = Slime();
        var name = PrefabLinks.RootOf(slime)!.Name;
        Copy(slime, "Plain", 5f);
        _session.SaveScene("Scenes/Other.brls");
        _session.SaveScene("Scenes/Main.brls");
        var prefab = _session.Assets.FullPath(slime.Prefab.Guid);
        var other = Path.Combine(_session.Assets.AssetsDirectory, "Scenes", "Other.brls");
        var before = (File.ReadAllText(prefab), File.ReadAllText(other));

        slime.Name = "Slime 3";
        slime.GetComponent<SpriteRenderer>()!.SortingOrder = 5;
        _session.Edited("Edit");
        PrefabLinks.Apply(_session, slime);
        var after = (File.ReadAllText(prefab), File.ReadAllText(other));
        Assert.NotEqual(before.Item1, after.Item1);
        Assert.NotEqual(before.Item2, after.Item2);
        Assert.Equal(name, _session.Serializer.Deserialize(after.Item1, "prefab").Scene.RootObjects[0].Name); // not "Slime 3"

        _session.History.Undo();
        Assert.Equal(before, (File.ReadAllText(prefab), File.ReadAllText(other)));
        Assert.Equal(5, Named("Slime 3").GetComponent<SpriteRenderer>()!.SortingOrder); // the edit before it is a step of its own
        _session.History.Redo();
        Assert.Equal(after, (File.ReadAllText(prefab), File.ReadAllText(other)));

        File.WriteAllText(other, before.Item2); // somebody else was here
        _session.History.Undo();
        Assert.Equal(before, (File.ReadAllText(prefab), File.ReadAllText(other)));
    }

    [Fact]
    public void AMapDrawnAgain_ChangesItsCopies_AndLeavesWhatWasPutInThem()
    {
        void Draw(string things)
        {
            File.WriteAllText(Path.Combine(_root, "Assets", "level.tmx"), $"""<map orientation="orthogonal" width="4" height="4" tilewidth="8" tileheight="8"><objectgroup name="things">{things}</objectgroup></map>""");
            _session.Assets.Refresh();
            ArtImporter.Import(_session.Assets, _session.Registry, "level.tmx", (prefab, json) => PrefabLinks.Replace(_session, prefab, json));
        }

        Draw("""<object id="1" name="door" x="8" y="8"><point/></object>""");
        Assert.True(_session.Assets.TryGetGuid("level.brlsprefab", out var map));
        var copy = _session.Scene.Instantiate(new AssetRef(map));
        (copy.Name, copy.Prefab) = ("Level", new AssetRef(map));
        copy.Transform.Position = new Vector3(7f, 0f, 0f);
        _session.Scene.CreateGameObject("Boss", copy.Transform);
        _session.Edited("Edit");

        Draw("""<object id="1" name="door" x="16" y="8"><point/></object><object id="2" name="chest" x="0" y="0"><point/></object>""");
        var level = Named("Level");
        Assert.Equal((7f, 9f), (level.Transform.Position.X, Named("door").Transform.Position.X));
        Assert.Equal(["things", "Boss"], level.Transform.Children.Select(c => c.GameObject.Name));
        Assert.NotNull(Named("chest"));
    }

    [Fact]
    public void Reverting_MakesACopyLikeThePrefab_ButNotItsNameAndPlace()
    {
        var copy = Copy(Slime(), "Mine", 4f);
        copy.GetComponent<SpriteRenderer>()!.SortingOrder = 9;
        copy.GetComponent<Camera>()!.Destroy();
        copy.Transform.Find("Eye")!.GameObject.Destroy();
        PrefabLinks.Revert(_session, copy);
        var now = Named("Mine");
        Assert.Equal((copy.Id, 1, 4f), (now.Id, now.GetComponent<SpriteRenderer>()!.SortingOrder, now.Transform.Position.X));
        Assert.NotNull(now.GetComponent<Camera>());
        Assert.Single(now.Transform.Children);
    }

    [Fact]
    public void TheLinkIsSaved_ButNotInThePrefabItself_AndACopyInItselfIsRefused()
    {
        var slime = Slime();
        Assert.DoesNotContain("\"prefab\"", File.ReadAllText(Path.Combine(_root, "Assets", "Prefabs", "Slime.brlsprefab")));
        _session.SaveScene();
        _session.OpenScene("Scenes/Main.brls");
        Assert.Equal(slime.Prefab, Named("Slime").Prefab);
        Assert.Equal(Named("Slime"), PrefabLinks.RootOf(Named("Slime").Transform.Find("Eye")!.GameObject));
        Copy(slime, "Inner", 0f).Transform.SetParent(Named("Slime").Transform);
        Assert.Throws<InvalidOperationException>(() => PrefabLinks.Apply(_session, Named("Slime")));
    }
}

public sealed class SheetAndListTests
{
    private sealed class Holder : Component
    {
        public int[] Numbers = [1, 2];
        public List<string> Names = ["a"];
        public Rect Area = new(1f, 2f, 3f, 4f);
        public List<Holder[]> Deep = [];
    }

    [Fact]
    public void ListsAndRects_AreEditable()
    {
        var members = MemberInspector.GetMembers(typeof(Holder)).ToDictionary(m => m.DisplayName);
        Assert.Equal((MemberKind.List, MemberKind.Int), (members["Numbers"].Kind, members["Numbers"].Element!.Kind));
        Assert.Equal(MemberKind.String, members["Names"].Element!.Kind);
        Assert.Equal(MemberKind.Rect, members["Area"].Kind);
        Assert.Equal(MemberKind.Unsupported, members["Deep"].Kind);
        var holder = new Holder();
        Assert.True(members["Numbers"].TrySetValue(holder, members["Numbers"].NewList([4, 5, 6]), out _));
        Assert.True(members["Names"].TrySetValue(holder, members["Names"].NewList(["x", "y"]), out _));
        Assert.Equal([4, 5, 6], holder.Numbers);
        Assert.Equal(["x", "y"], holder.Names);
    }

    [Fact]
    public void ASheet_IsCutIntoCells_AndItsAnimationIsValid()
    {
        var sheet = SpriteSheet.Guess(64, 16);
        Assert.Equal((16, 16, 4, 1), (sheet.CellWidth, sheet.CellHeight, sheet.Columns, sheet.Rows));
        Assert.Equal(32, SpriteSheet.Guess(50, 32) with { CellWidth = 25 } is var odd ? odd.CellHeight : 0);
        Assert.Equal(2, sheet.CellAt(40f, 3f));
        Assert.Null(sheet.CellAt(70f, 3f));
        Assert.Equal(new Rect(32, 0, 16, 16), sheet.CellRect(2));
        var clip = Serialization.SpriteAnimationClip.Parse(sheet.ClipJson(Guid.NewGuid(), [0, 1, 2, 1]), "clip");
        Assert.Equal([0, 1, 2, 1], clip.Frames);
    }

    [Fact]
    public void Tiles_AreFilledInRectangles_AndInPlacesWithAnEnd()
    {
        var map = new Scene("Test").CreateGameObject("Map").AddComponent<Tilemap>();
        Assert.Equal(20, TilePainter.Rectangle(map, new Vector2(4.5f, 3.5f), new Vector2(0.5f, 0.5f), 1));
        Assert.Equal(6, TilePainter.Rectangle(map, new Vector2(1.5f, 1.5f), new Vector2(3.5f, 2.5f), -1));
        Assert.Equal(-1, TilePainter.Fill(map, new Vector2(9f, 9f), 2)); // the sky has no end
        Assert.Equal(14, map.Count);
        Assert.Equal(6, TilePainter.Fill(map, new Vector2(2.5f, 1.5f), 2));
        Assert.Equal(14, TilePainter.Fill(map, new Vector2(0.5f, 0.5f), 3));
        Assert.Equal((2, 3, 20), (map.GetTile(2, 1), map.GetTile(0, 0), map.Count));
    }
}
