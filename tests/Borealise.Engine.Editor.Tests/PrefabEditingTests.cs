// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

/// <summary>What a copy has different, one change at a time; a prefab open by itself; variants.</summary>
public sealed class PrefabEditingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-prefab-").FullName;
    private readonly EditorSession _session;

    public PrefabEditingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        foreach (var name in new[] { "Main", "Other" })
        {
            File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", $"{name}.brls"), $$"""{ "schemaVersion": 2, "name": "{{name}}", "gameObjects": [] }""");
        }

        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls" }""");
        var registry = Build.EngineModuleSet.CreateRegistry();
        registry.Register<Follows>();
        _session = new EditorSession(GameProject.Load(_root), registry);
        _session.OpenScene("Scenes/Main.brls");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private GameObject Named(string name) => _session.Scene.Find(name)!;

    private static SpriteRenderer Sprite(GameObject of) => of.GetComponent<SpriteRenderer>()!;

    private SpriteRenderer Eye(string of) => Sprite(Named(of).Transform.Find("Eye")!.GameObject);

    private string Disk(string path) => File.ReadAllText(Path.Combine(_root, "Assets", path));

    /// <summary>A slime with an eye, its prefab, and one more copy of it, which is returned.</summary>
    private GameObject SlimeAndCopy()
    {
        var slime = _session.Scene.CreateGameObject("Slime");
        slime.AddComponent<SpriteRenderer>().SortingOrder = 1;
        slime.AddComponent<Camera>();
        _session.Scene.CreateGameObject("Eye", slime.Transform).AddComponent<SpriteRenderer>();
        _session.Scene.CreateGameObject("Tail", slime.Transform);
        _session.CreatePrefab(slime, "Prefabs/Slime.brlsprefab");
        return Copy(slime.Prefab, "Own");
    }

    private GameObject Copy(AssetRef of, string name)
    {
        var copy = _session.Scene.Instantiate(of);
        PrefabLinks.Link(_session, copy, of.Guid);
        copy.Name = name;
        copy.Transform.Position = new Vector3(5f, 0f, 0f);
        _session.Edited("Copy");
        _session.History.Commit();
        return copy;
    }

    private IReadOnlyList<PrefabChange> Changes(string of) => PrefabLinks.Changes(_session, Named(of));

    private void ChangeOwn()
    {
        var own = Named("Own");
        Sprite(own).SortingOrder = 7;
        Sprite(own).FlipX = true;
        Eye("Own").Enabled = false;
        own.GetComponent<Camera>()!.Destroy();
        own.AddComponent<BoxCollider2D>();
        _session.Scene.CreateGameObject("Hat", own.Transform).AddComponent<SpriteRenderer>();
        own.Transform.Find("Tail")!.GameObject.Destroy();
        _session.Edited("Edit");
        _session.History.Commit();
    }

    [Fact]
    public void ACopy_TellsWhatIsDifferentOnIt()
    {
        SlimeAndCopy();
        Assert.Empty(Changes("Own")); // its name and place are its own

        ChangeOwn();
        Assert.Equal(
        [
            "Value Own flipX", "Value Own sortingOrder", "ComponentAdded Own ", "ComponentRemoved Own ", "ObjectRemoved Tail ", "Value Eye enabled", "ObjectAdded Hat ",
        ], Changes("Own").Select(c => $"{c.Kind} {c.ObjectName} {c.Member}"));
        Assert.Empty(Changes("Slime"));
    }

    [Fact]
    public void TheListOfChanges_SaysThemInWords()
    {
        var own = SlimeAndCopy();
        ChangeOwn();
        own.Transform.LocalScale = new Vector3(2f, 1f, 1f);
        var words = Changes("Own").Select(c => $"{Shell.Properties.PrefabChangesView.What(c)}: {Shell.Properties.PrefabChangesView.Said(c.InPrefab, _session, Named("Own"))} > {Shell.Properties.PrefabChangesView.Said(c.Here, _session, Named("Own"))}").ToList();
        Assert.Contains("Scale: 1, 1, 1 > 2, 1, 1", words);
        Assert.Contains("Sprite Renderer: Sorting Order: 1 > 7", words);
        Assert.Contains("Sprite Renderer: Flip X: off > on", words);
        Assert.Contains("Removed Camera: nothing > nothing", words);
    }

    [Fact]
    public void OneChangeAtATime_GoesBack_AndTheOthersStay()
    {
        SlimeAndCopy();
        ChangeOwn();
        var own = Named("Own").Id;
        var before = _session.Capture();
        foreach (var left in Enumerable.Range(0, 7).Reverse())
        {
            var change = Changes("Own")[0];
            PrefabLinks.Revert(_session, [(own, change)]);
            Assert.Equal(left, Changes("Own").Count);
            Assert.DoesNotContain(Changes("Own"), change.IsSame);
        }

        Assert.Equal((1, false, true), (Sprite(Named("Own")).SortingOrder, Sprite(Named("Own")).FlipX, Eye("Own").Enabled));
        Assert.Equal(["Eye", "Tail"], Named("Own").Transform.Children.Select(c => c.GameObject.Name));
        Assert.Equal(5f, Named("Own").Transform.Position.X);
        for (var i = 0; i < 7; i++)
        {
            _session.History.Undo();
        }

        Assert.Equal(before, _session.Capture());
    }

    [Fact]
    public void OneChangeAtATime_GoesToThePrefab_AndToTheOtherCopies()
    {
        SlimeAndCopy();
        ChangeOwn();
        Sprite(Named("Slime")).FlipX = true; // as the prefab is to be: an own value of this copy that stays
        foreach (var left in Enumerable.Range(0, 7).Reverse())
        {
            PrefabLinks.Apply(_session, Named("Own"), Changes("Own")[0]);
            Assert.Equal(left, Changes("Own").Count);
        }

        Assert.Empty(Changes("Slime"));
        Assert.Equal((7, true, false), (Sprite(Named("Slime")).SortingOrder, Sprite(Named("Slime")).FlipX, Eye("Slime").Enabled));
        Assert.Equal(["Eye", "Hat"], Named("Slime").Transform.Children.Select(c => c.GameObject.Name));
        Assert.NotNull(Named("Slime").GetComponent<BoxCollider2D>());
        Assert.Null(Named("Slime").GetComponent<Camera>());

        // The hat is the prefab's now, on both.
        Sprite(Named("Own").Transform.Find("Hat")!.GameObject).SortingOrder = 3;
        PrefabLinks.Apply(_session, Named("Own"), Assert.Single(Changes("Own")));
        Assert.Equal(3, Sprite(Named("Slime").Transform.Find("Hat")!.GameObject).SortingOrder);
        Assert.Equal(2, Named("Slime").Transform.Children.Count);
    }

    [Fact]
    public void AnObjectPutElsewhere_GoesBackOrToThePrefab()
    {
        SlimeAndCopy();
        void Put()
        {
            Named("Own").Transform.Find("Eye")!.SetParent(Named("Own").Transform.Find("Tail"));
            _session.Edited("Move");
            _session.History.Commit();
        }

        Put();
        var change = Assert.Single(Changes("Own"));
        Assert.Equal(PrefabChangeKind.ObjectMoved, change.Kind);
        PrefabLinks.Revert(_session, [(Named("Own").Id, change)]);
        Assert.Empty(Changes("Own"));
        Put();
        PrefabLinks.Apply(_session, Named("Own"), Assert.Single(Changes("Own")));
        Assert.NotNull(Named("Slime").Transform.Find("Tail")!.Find("Eye"));
    }

    [Fact]
    public void WhatPointsAtTheScene_IsAChangeThePrefabCannotTake()
    {
        var own = SlimeAndCopy();
        Named("Slime").AddComponent<Follows>();
        PrefabLinks.Apply(_session, Named("Slime"));
        var player = _session.Scene.CreateGameObject("Player");
        Named("Own").GetComponent<Follows>()!.Whom = player;
        var change = Assert.Single(Changes("Own"));
        Assert.True(change.PointsOutside);
        Assert.Throws<InvalidOperationException>(() => PrefabLinks.Apply(_session, Named("Own"), change));
        PrefabLinks.Revert(_session, [(Named("Own").Id, change)]);
        Assert.Null(Named("Own").GetComponent<Follows>()!.Whom);

        // Its own eye is inside: each copy says it with its own.
        Named("Own").GetComponent<Follows>()!.Whom = Eye("Own").GameObject;
        change = Assert.Single(Changes("Own"));
        Assert.False(change.PointsOutside);
        PrefabLinks.Apply(_session, Named("Own"), change);
        Assert.Same(Eye("Slime").GameObject, Named("Slime").GetComponent<Follows>()!.Whom);
        Assert.Empty(Changes("Own"));
    }

    [Fact]
    public void APrefabOpenByItself_BringsItsSavesToEveryCopy_AndTheSceneIsAsItWas()
    {
        var own = SlimeAndCopy();
        Eye("Own").SortingOrder = 77;
        _session.SaveScene("Scenes/Other.brls");
        _session.SaveScene("Scenes/Main.brls");
        Named("Slime").Transform.Position = new Vector3(-3f, 0f, 0f); // not saved
        _session.Edited("Move");
        _session.History.Commit();
        _session.Selection.Select(Named("Own"));
        var (scene, other) = (_session.Capture(), Disk("Scenes/Other.brls"));

        _session.OpenPrefab(own.Prefab.Guid);
        Assert.Equal(("Prefabs/Slime.brlsprefab", false, "Scenes/Main.brls"), (_session.ScenePath, _session.IsDirty, _session.SceneBelow));
        Assert.Equal("Slime", Assert.Single(_session.Scene.RootObjects).Name);
        Assert.False(_session.History.CanUndo);
        Named("Eye").Name = "Oko";
        Sprite(Named("Oko")).FlipX = true;
        _session.Scene.CreateGameObject("Hat"); // put beside the prefab: goes into it
        _session.Edited("Edit");
        Assert.True(_session.IsDirty);
        _session.SaveScene();
        Assert.Equal((false, 4), (_session.IsDirty, _session.LastSaved.Copies));
        Assert.Null(_session.Disk.News(Path.Combine(_root, "Assets", "Prefabs", "Slime.brlsprefab")));
        Sprite(Named("Slime")).SortingOrder = 4;
        _session.Edited("Edit");
        _session.SaveScene();
        Sprite(Named("Slime")).SortingOrder = 5; // not saved
        _session.Edited("Edit");

        _session.LeavePrefab();
        Assert.Equal(("Scenes/Main.brls", true, false), (_session.ScenePath, _session.IsDirty, _session.InPrefab));
        Assert.Equal(Named("Own").Id, _session.Selection.Id);
        Assert.Equal((-3f, 4), (Named("Slime").Transform.Position.X, Sprite(Named("Slime")).SortingOrder));
        var eye = Sprite(Named("Own").Transform.Find("Oko")!.GameObject);
        Assert.Equal((77, true), (eye.SortingOrder, eye.FlipX));
        Assert.NotNull(Named("Own").Transform.Find("Hat"));
        Assert.Empty(PrefabLinks.Changes(_session, Named("Slime")));

        // One step takes all of it back, in the files too, and brings it again.
        _session.History.Undo();
        Assert.Equal((scene, other), (_session.Capture(), Disk("Scenes/Other.brls")));
        Assert.DoesNotContain("Oko", Disk("Prefabs/Slime.brlsprefab"), StringComparison.Ordinal);
        _session.History.Redo();
        Assert.Contains("Oko", Disk("Prefabs/Slime.brlsprefab"), StringComparison.Ordinal);
        _session.History.Undo();
        _session.History.Undo(); // the move from before
        Assert.Equal(0f, Named("Slime").Transform.Position.X);
    }

    [Fact]
    public void APrefabOpenedFromAPrefab_ChangesTheOneItIsIn()
    {
        var own = SlimeAndCopy();
        var nest = _session.Scene.CreateGameObject("Nest");
        own.Transform.SetParent(nest.Transform);
        _session.CreatePrefab(nest, "Prefabs/Nest.brlsprefab");
        _session.Edited("Create Prefab");
        var (slime, inNest) = (own.Prefab.Guid, nest.Prefab.Guid);

        _session.OpenPrefab(inNest);
        _session.OpenPrefab(slime);
        Assert.Throws<InvalidOperationException>(() => _session.OpenPrefab(inNest));
        Sprite(Named("Slime")).SortingOrder = 9;
        _session.Edited("Edit");
        _session.SaveScene();
        _session.LeavePrefab();
        Assert.Equal(("Prefabs/Nest.brlsprefab", false, 9), (_session.ScenePath, _session.IsDirty, Sprite(Named("Own")).SortingOrder));
        Assert.Contains("\"sortingOrder\": 9", Disk("Prefabs/Nest.brlsprefab"), StringComparison.Ordinal);

        _session.History.Undo();
        Assert.Equal((1, false), (Sprite(Named("Own")).SortingOrder, _session.IsDirty));
        Assert.DoesNotContain("\"sortingOrder\": 9", Disk("Prefabs/Slime.brlsprefab"), StringComparison.Ordinal);
        _session.History.Redo();

        // It cannot go into what it contains.
        _session.Scene.Instantiate(new AssetRef(inNest), Named("Nest").Transform).Prefab = new AssetRef(inNest);
        _session.Edited("Put");
        Assert.Throws<InvalidOperationException>(() => _session.SaveScene());
        _session.LeavePrefab();
        Assert.Equal((9, 9), (Sprite(Named("Own")).SortingOrder, Sprite(Named("Slime")).SortingOrder));
        Assert.Empty(Changes("Nest"));
    }

    [Fact]
    public void ScriptsLoadedAgain_LeaveAnOpenPrefabAndWhatIsUnderIt()
    {
        var own = SlimeAndCopy();
        _session.OpenPrefab(own.Prefab.Guid);
        Sprite(Named("Slime")).SortingOrder = 6;
        _session.Edited("Edit");
        _session.History.Commit();
        _session.ReplaceAfterScriptReload(_session.Serializer.Deserialize(_session.Capture()).Scene);
        _session.SaveScene();
        _session.History.Undo();
        Assert.Equal((1, true), (Sprite(Named("Slime")).SortingOrder, _session.IsDirty));
        _session.LeavePrefab();
        Assert.Equal(6, Sprite(Named("Own")).SortingOrder);
    }

    [Fact]
    public void AVariant_FollowsItsPrefab_AndSoDoItsCopiesAndItsVariants()
    {
        var own = SlimeAndCopy();
        var slime = own.Prefab.Guid;
        Sprite(own).SortingOrder = 50;
        var fast = _session.CreatePrefab(own, "Prefabs/Fast.brlsprefab", variant: true);
        var fastest = _session.CreateVariant(fast, "Prefabs/Fastest.brlsprefab");
        Copy(new AssetRef(fastest), "Third");
        _session.SaveScene();
        Assert.Equal((fast, 0, 0), (Named("Own").Prefab.Guid, Changes("Own").Count, Changes("Third").Count));
        Assert.Equal(50, Sprite(Named("Third")).SortingOrder);

        // Its own value stays all the way down; what it did not change follows.
        _session.OpenPrefab(slime);
        Sprite(Named("Slime")).SortingOrder = 2;
        Eye("Slime").SortingOrder = 8;
        _session.Scene.CreateGameObject("Hat", Named("Slime").Transform);
        _session.Edited("Edit");
        _session.SaveScene();
        _session.LeavePrefab();
        foreach (var copy in new[] { "Own", "Third" })
        {
            Assert.Equal((50, 8), (Sprite(Named(copy)).SortingOrder, Eye(copy).SortingOrder));
            Assert.Single(Named(copy).Transform.Children, c => c.GameObject.Name == "Hat");
            Assert.Empty(Changes(copy));
        }

        // Open by itself it is a copy of its prefab, and shows what is different.
        _session.OpenPrefab(fast);
        var root = Assert.Single(_session.Scene.RootObjects);
        Assert.Equal((slime, 50), (root.Prefab.Guid, Sprite(root).SortingOrder));
        Assert.Equal("sortingOrder", Assert.Single(PrefabLinks.Changes(_session, root)).Member);
        Sprite(root).SortingOrder = 60;
        _session.Edited("Edit");
        _session.SaveScene();
        _session.LeavePrefab();
        Assert.Equal((2, 60, 60), (Sprite(Named("Slime")).SortingOrder, Sprite(Named("Own")).SortingOrder, Sprite(Named("Third")).SortingOrder));

        // Applying a copy of a variant leaves it a variant.
        Eye("Own").FlipX = true;
        PrefabLinks.Apply(_session, Named("Own"));
        Assert.Contains($"\"prefab\": \"asset:{slime}\"", Disk("Prefabs/Fast.brlsprefab"), StringComparison.Ordinal);
        Assert.True(Eye("Third").FlipX);
        Eye("Slime").SortingOrder = 11;
        PrefabLinks.Apply(_session, Named("Slime"));
        Assert.Equal((11, 11), (Eye("Own").SortingOrder, Eye("Third").SortingOrder));

        // And it cannot be in what it follows.
        Copy(new AssetRef(fastest), "In").Transform.SetParent(Named("Slime").Transform);
        Assert.Throws<InvalidOperationException>(() => PrefabLinks.Apply(_session, Named("Slime")));
    }
}

public sealed class Follows : Component
{
    public GameObject? Whom;
}
