// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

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
        _session = new EditorSession(GameProject.Load(_root), Registry());
        _session.OpenScene("Scenes/Main.brls");
    }

    private static ComponentRegistry Registry()
    {
        var registry = Build.EngineModuleSet.CreateRegistry();
        registry.Register<Aim>();
        return registry;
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
        PrefabLinks.Link(_session, copy, of.Prefab.Guid);
        copy.Name = name;
        copy.Transform.Position = new Vector3(x, 0f, 0f);
        return copy;
    }

    private Transform Child(string copy, string path) => path.Split('/').Aggregate(Named(copy).Transform,
        (at, name) => at.Find(name) ?? throw new InvalidOperationException($"No {name} in {at.GameObject.Name}: {string.Join(", ", at.Children.Select(c => c.GameObject.Name))}"));

    private static int Order(Transform of) => of.GetComponent<SpriteRenderer>()!.SortingOrder;

    [Fact]
    public void AChildRenamedOrMovedInThePrefab_KeepsWhatTheCopiesHaveOnIt()
    {
        var slime = Slime();
        _session.Scene.CreateGameObject("Tail", slime.Transform).AddComponent<SpriteRenderer>();
        PrefabLinks.Apply(_session, slime);
        Copy(Named("Slime"), "Own", 9f);
        Child("Own", "Eye").GetComponent<SpriteRenderer>()!.SortingOrder = 77;
        Child("Own", "Tail").GetComponent<SpriteRenderer>()!.SortingOrder = 88;
        var eye = Child("Own", "Eye").GameObject.Id;
        _session.SaveScene("Scenes/Other.brls");
        _session.SaveScene("Scenes/Main.brls");

        // Renamed, put after the tail, and the tail into a new object.
        Child("Slime", "Eye").GameObject.Name = "Oko";
        Child("Slime", "Oko").GetComponent<SpriteRenderer>()!.FlipX = true;
        var back = _session.Scene.CreateGameObject("Back", Named("Slime").Transform);
        Child("Slime", "Tail").SetParent(back.Transform);
        _session.Edited("Edit");
        PrefabLinks.Apply(_session, Named("Slime"));

        void Check(int oko)
        {
            Assert.Equal(["Oko", "Back"], Named("Own").Transform.Children.Select(c => c.GameObject.Name));
            Assert.Equal((eye, 77, true), (Child("Own", "Oko").GameObject.Id, Order(Child("Own", "Oko")), Child("Own", "Oko").GetComponent<SpriteRenderer>()!.FlipX));
            Assert.Equal(88, Order(Child("Own", "Back/Tail")));
            Assert.Equal(oko, Order(Child("Slime", "Oko")));
        }

        Check(0);

        // And from the other copy: the ids in the prefab are still the same ones.
        Child("Own", "Oko").GameObject.Name = "Eye 2";
        PrefabLinks.Apply(_session, Named("Own"));
        Assert.Equal((77, 88), (Order(Child("Slime", "Eye 2")), Order(Child("Slime", "Back/Tail"))));
        _session.OpenScene("Scenes/Other.brls");
        Assert.Equal((eye, 77), (Child("Own", "Eye 2").GameObject.Id, Order(Child("Own", "Eye 2"))));
        Assert.Equal(["Eye 2", "Back"], Named("Slime").Transform.Children.Select(c => c.GameObject.Name));
        Assert.Equal(_session.Scene.GameObjects.Count, _session.Scene.GameObjects.Select(g => g.Id).Distinct().Count());
        Assert.Empty(_session.LastLoadDiagnostics);
    }

    [Fact]
    public void AnOldScene_RemembersItsCopiesOnceOpened()
    {
        var slime = Slime();
        Copy(slime, "Own", 9f);
        Child("Own", "Eye").GetComponent<SpriteRenderer>()!.SortingOrder = 77;
        _session.SaveScene("Scenes/Old.brls");
        var file = _session.Project.ResolveAsset("Scenes/Old.brls");
        var with = File.ReadAllText(file);
        var old = Newtonsoft.Json.Linq.JObject.Parse(with);
        old.Descendants().OfType<Newtonsoft.Json.Linq.JProperty>().Where(p => p.Name == "source").ToList().ForEach(p => p.Remove());
        File.WriteAllText(file, old.ToString());
        Assert.DoesNotContain("\"source\"", File.ReadAllText(file));

        _session.OpenScene("Scenes/Old.brls");
        Assert.False(_session.IsDirty);
        _session.SaveScene();
        Assert.Equal(with, File.ReadAllText(file)); // nothing but the keys

        File.WriteAllText(file, old.ToString());
        _session.OpenScene("Scenes/Old.brls");
        Child("Slime", "Eye").GameObject.Name = "Oko";
        PrefabLinks.Apply(_session, Named("Slime"));
        Assert.Equal(77, Order(Child("Own", "Oko")));
    }

    [Fact]
    public void WhatACopyMovedOrDoubled_StaysItsOwn()
    {
        var slime = Slime();
        Copy(slime, "Own", 9f);
        var hat = _session.Scene.CreateGameObject("Hat", Named("Own").Transform);
        Child("Own", "Eye").SetParent(hat.Transform);
        var twin = ObjectCopies.Paste(_session, _session.Scene, _session.Serializer.SerializePrefab(Child("Own", "Hat/Eye").GameObject), Child("Own", "Hat/Eye").GameObject);
        twin.GetComponent<SpriteRenderer>()!.SortingOrder = 5;
        Child("Slime", "Eye").GetComponent<SpriteRenderer>()!.SortingOrder = 33;
        Child("Slime", "Eye").GameObject.Name = "Oko";
        PrefabLinks.Apply(_session, Named("Slime"));
        Assert.Equal(["Hat"], Named("Own").Transform.Children.Select(c => c.GameObject.Name));
        Assert.Equal((33, 5), (Order(Child("Own", "Hat/Oko")), Order(Child("Own", "Hat/Eye 1"))));

        PrefabLinks.Revert(_session, Named("Own"));
        Assert.Equal(["Oko"], Named("Own").Transform.Children.Select(c => c.GameObject.Name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APrefabInAPrefab_ComesOutTheSame_WhicheverIsAppliedFirst(bool innerFirst)
    {
        var slime = Slime();
        var room = _session.Scene.CreateGameObject("Room");
        Copy(slime, "Left", 1f).Transform.SetParent(room.Transform);
        Copy(slime, "Right", 2f).Transform.SetParent(room.Transform);
        _session.CreatePrefab(room, "Prefabs/Room.brlsprefab");
        Copy(room, "Room 2", 5f);
        Child("Room 2", "Right/Eye").GetComponent<SpriteRenderer>()!.SortingOrder = 77;

        void Inner()
        {
            Child("Slime", "Eye").GameObject.Name = "Oko";
            _session.Scene.CreateGameObject("Mouth", Named("Slime").Transform).AddComponent<SpriteRenderer>();
            PrefabLinks.Apply(_session, Named("Slime"));
        }

        void Outer()
        {
            Child("Room", "Left").GameObject.Name = "West";
            _session.Scene.CreateGameObject("Lamp", Named("Room").Transform);
            PrefabLinks.Apply(_session, Named("Room"));
        }

        foreach (var step in innerFirst ? new Action[] { Inner, Outer } : [Outer, Inner])
        {
            step();
        }

        foreach (var name in new[] { "Room", "Room 2" })
        {
            Assert.Equal(["West", "Right", "Lamp"], Named(name).Transform.Children.Select(c => c.GameObject.Name));
            Assert.All(Named(name).Transform.Children.Take(2), s => Assert.Equal(["Oko", "Mouth"], s.Children.Select(c => c.GameObject.Name)));
        }

        Assert.Equal((0, 77), (Order(Child("Room 2", "West/Oko")), Order(Child("Room 2", "Right/Oko"))));
        Child("Room", "Right/Mouth").GameObject.Name = "Beak"; // came through the inner one, now renamed through the outer
        Child("Room 2", "Right/Mouth").GetComponent<SpriteRenderer>()!.SortingOrder = 44;
        PrefabLinks.Apply(_session, Named("Room"));
        Assert.Equal(44, Order(Child("Room 2", "Right/Beak")));
        Assert.Equal(2, Child("Room 2", "Right").Children.Count);
    }

    [Fact]
    public void WhatPointsOutOfThePrefab_IsEmptyInIt_AndStaysOnTheCopy()
    {
        var player = _session.Scene.CreateGameObject("Player");
        var turret = _session.Scene.CreateGameObject("Turret");
        var barrel = _session.Scene.CreateGameObject("Barrel", turret.Transform);
        var aim = turret.AddComponent<Aim>();
        (aim.Target, aim.Barrel, aim.Others) = (player.Transform, barrel, [player, barrel]);
        Assert.Equal(["Turret: Target", "Turret: Others"], PrefabLinks.PointsOutside(_session, turret));
        _session.CreatePrefab(turret, "Prefabs/Turret.brlsprefab");
        Assert.Same(player.Transform, aim.Target);

        var file = _session.Assets.FullPath(turret.Prefab.Guid);
        Assert.DoesNotContain(player.Id.ToString(), File.ReadAllText(file));
        Copy(turret, "Other", 3f).GetComponent<Aim>()!.Target = Named("Player").Transform;
        aim.Speed = 4f;
        PrefabLinks.Apply(_session, turret);

        Assert.DoesNotContain(player.Id.ToString(), File.ReadAllText(file));
        foreach (var name in new[] { "Turret", "Other" })
        {
            var now = Named(name).GetComponent<Aim>()!;
            Assert.Equal((4f, "Player"), (now.Speed, now.Target!.GameObject.Name));
            Assert.Same(Named(name).Transform.Find("Barrel")!.GameObject, now.Barrel);
        }

        PrefabLinks.Apply(_session, Named("Other")); // whose parts have other ids than the prefab's
        var inside = _session.Serializer.Deserialize(File.ReadAllText(file)).Scene.Find("Turret")!.GetComponent<Aim>()!;
        Assert.Equal(("Barrel", null), (inside.Barrel!.Name, inside.Target));
    }

    public sealed class Aim : Component
    {
        public Transform? Target;
        public GameObject? Barrel;
        public List<GameObject?> Others = [];
        public float Speed = 1f;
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
}
