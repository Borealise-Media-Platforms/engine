// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.Editor.Tests;

public sealed class KeptChangesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-kept-").FullName;
    private readonly EditorSession _session;
    private readonly PlayModeController _play;

    public KeptChangesTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"), """{ "schemaVersion": 1, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Other.brls"), """{ "schemaVersion": 1, "name": "Other", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls" }""");
        _session = new EditorSession(GameProject.Load(_root), ComponentRegistry.CreateDefault().Register<Turret>().Register<Extra>().Register<Thrower>());
        _session.OpenScene("Scenes/Main.brls");
        _play = new PlayModeController(_session, NullLoggerFactory.Instance);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Turret Add(string name, float speed, GameObject? target = null)
    {
        var turret = _session.Scene.CreateGameObject(name).AddComponent<Turret>();
        (turret.Speed, turret.Target) = (speed, target);
        return turret;
    }

    private void Start()
    {
        _session.Edited("Setup");
        _session.History.Commit();
        _session.SaveScene();
        _play.Play();
    }

    private GameObject Played(string name) => _play.PlayScene!.Find(name)!;

    private GameObject Edited(string name) => _session.Scene.Find(name)!;

    [Fact]
    public void WhatIsMarkedStays_TheRestGoesBack_InOneStep()
    {
        Add("A", 1f);
        Add("B", 1f);
        Start();
        var (a, b) = (Played("A").GetComponent<Turret>()!, Played("B").GetComponent<Turret>()!);
        (a.Speed, a.Enabled, b.Speed) = (5f, false, 5f);
        a.Transform.Position = new Vector2(9f, 9f);
        b.Transform.Position = new Vector2(3f, 4f);
        _play.Kept.Keep(a);
        _play.Kept.Keep(b.Transform);
        Assert.True(_play.Kept.IsKept(a));
        Assert.False(_play.Kept.IsKept(a.Transform));
        _play.Stop();

        var kept = Edited("A").GetComponent<Turret>()!;
        Assert.Equal((5f, false, Vector2.Zero), (kept.Speed, kept.Enabled, (Vector2)kept.Transform.Position));
        Assert.Equal((1f, new Vector2(3f, 4f)), (Edited("B").GetComponent<Turret>()!.Speed, (Vector2)Edited("B").Transform.Position));
        Assert.True(_session.IsDirty);
        Assert.Equal((0, KeptChanges.UndoLabel), (_play.Kept.Count, _session.History.UndoLabel));

        _session.History.Undo();
        Assert.Equal((1f, true), (Edited("A").GetComponent<Turret>()!.Speed, Edited("A").GetComponent<Turret>()!.Enabled));
        Assert.Equal(Vector2.Zero, (Vector2)Edited("B").Transform.Position);
        Assert.False(_session.IsDirty);
        _session.History.Redo();
        Assert.Equal(5f, Edited("A").GetComponent<Turret>()!.Speed);
    }

    [Fact]
    public void AMarkTakenBackOrOfNothingNew_LeavesTheSceneAsItWas()
    {
        Add("A", 1f);
        Start();
        var turret = Played("A").GetComponent<Turret>()!;
        _play.Kept.Keep(turret);
        _play.Kept.Keep(turret.Transform);
        turret.Speed = 9f; // the game's doing, after the mark
        var undo = _session.History.UndoLabel;
        _play.Stop();
        Assert.Equal((1f, false, undo), (Edited("A").GetComponent<Turret>()!.Speed, _session.IsDirty, _session.History.UndoLabel));

        _play.Play();
        turret = Played("A").GetComponent<Turret>()!;
        turret.Speed = 9f;
        _play.Kept.Keep(turret);
        _play.Kept.Forget(turret);
        _play.Stop();
        Assert.Equal(1f, Edited("A").GetComponent<Turret>()!.Speed);
    }

    [Fact]
    public void WhatTheUserChangesAfterTheMark_IsKeptToo_AndAnObjectDestroyedLaterIsStillApplied()
    {
        Add("A", 1f);
        Start();
        var turret = Played("A").GetComponent<Turret>()!;
        turret.Speed = 2f;
        _play.Kept.Keep(turret);
        turret.Speed = 3f;
        _play.Kept.Changed([turret.GameObject]);
        turret.GameObject.Destroy();
        _play.Tick(0.1);
        Assert.Null(_play.PlayScene!.Find("A"));
        _play.Stop();
        Assert.Equal(3f, Edited("A").GetComponent<Turret>()!.Speed);
    }

    [Fact]
    public void AnEditOfAnotherComponent_LeavesWhatWasMarkedAsItWas()
    {
        Add("A", 1f);
        Start();
        var turret = Played("A").GetComponent<Turret>()!;
        turret.Transform.Position = new Vector2(1f, 1f);
        _play.Kept.Keep(turret.Transform);
        _play.Kept.Keep(turret);
        turret.Transform.Position = new Vector2(8f, 8f); // the game goes on
        turret.Speed = 3f;
        _play.Kept.Changed([turret.GameObject], typeof(Turret));
        turret.Speed = 9f;
        _play.Kept.Changed([turret.GameObject], typeof(Extra));
        _play.Stop();
        Assert.Equal((3f, new Vector2(1f, 1f)), (Edited("A").GetComponent<Turret>()!.Speed, (Vector2)Edited("A").Transform.Position));
    }

    [Fact]
    public void AnEditOfAMadeObject_TakesOnlyThatComponent()
    {
        Start();
        var made = _play.PlayScene!.CreateGameObject("Made").AddComponent<Turret>();
        var extra = made.GameObject.AddComponent<Extra>();
        var child = _play.PlayScene.CreateGameObject("Child", made.Transform).AddComponent<Turret>();
        (made.Speed, extra.Size, child.Speed) = (1f, 1, 1f);
        _play.Kept.Keep(made);
        (made.Speed, extra.Size, child.Speed) = (5f, 5, 5f);
        made.Transform.Position = new Vector2(8f, 8f);
        _play.Kept.Changed([made.GameObject], typeof(Extra));
        _play.Kept.Changed([child.GameObject], typeof(Turret));
        var late = _play.PlayScene.CreateGameObject("Late", child.Transform);
        _play.PlayScene.CreateGameObject("Later", late.Transform);
        _play.Kept.Changed([late], typeof(Transform));
        _play.Stop();
        var kept = Edited("Made");
        Assert.Equal((1f, 5, Vector2.Zero), (kept.GetComponent<Turret>()!.Speed, kept.GetComponent<Extra>()!.Size, (Vector2)kept.Transform.Position));
        Assert.Equal(5f, Edited("Child").GetComponent<Turret>()!.Speed);
        Assert.Same(Edited("Late").Transform, Edited("Later").Transform.Parent);
    }

    [Fact]
    public void AComponentAddedWhilePlaying_IsAdded()
    {
        Add("A", 1f);
        Start();
        var extra = Played("A").AddComponent<Extra>();
        extra.Size = 7;
        _play.Kept.Keep(extra);
        _play.Stop();
        Assert.Equal(7, Edited("A").GetComponent<Extra>()!.Size);
        _session.History.Undo();
        Assert.Null(Edited("A").GetComponent<Extra>());
    }

    [Fact]
    public void AnObjectMadeWhilePlaying_IsKeptWhole_WithItsChildrenAndItsPlace()
    {
        Add("A", 1f).Transform.Position = new Vector2(10f, 0f);
        Start();
        var made = _play.PlayScene!.CreateGameObject("Made", Played("A").Transform);
        made.Transform.Position = new Vector2(12f, 1f);
        var child = _play.PlayScene.CreateGameObject("Child", made.Transform).AddComponent<Turret>();
        child.Target = Played("A");
        Assert.True(_play.Kept.IsMade(made));
        Assert.True(_play.CanKeep(made));
        _play.Kept.Keep(child.Transform); // only the child is asked for
        _play.Kept.Keep(made.Transform);
        Assert.True(_play.Kept.IsKept(child));
        _play.Stop();

        var kept = Edited("Made");
        Assert.Same(Edited("A").Transform, kept.Transform.Parent);
        Assert.Equal(new Vector2(12f, 1f), (Vector2)kept.Transform.Position);
        var turret = Assert.Single(kept.Transform.Children).GameObject.GetComponent<Turret>()!;
        Assert.Same(Edited("A"), turret.Target);
        Assert.Equal(3, _session.Scene.GameObjects.Count);
        _session.History.Undo();
        Assert.Null(_session.Scene.Find("Made"));
    }

    [Fact]
    public void AMadeObjectUnderOneThatIsNotKept_StaysWhereItWasInTheWorld()
    {
        Start();
        var parent = _play.PlayScene!.CreateGameObject("Parent");
        parent.Transform.Position = new Vector2(4f, 4f);
        var made = _play.PlayScene.CreateGameObject("Made", parent.Transform);
        made.Transform.LocalPosition = new Vector3(1f, 0f, 0f);
        _play.Kept.Keep(made.Transform);
        _play.Stop();
        Assert.Null(Edited("Made").Transform.Parent);
        Assert.Equal(new Vector2(5f, 4f), (Vector2)Edited("Made").Transform.Position);
    }

    [Fact]
    public void AReferenceToSomethingMadeAndNotKept_StaysAsItWas()
    {
        var target = _session.Scene.CreateGameObject("Target");
        Add("A", 1f, target).Others.Add(target);
        Start();
        var turret = Played("A").GetComponent<Turret>()!;
        var bullet = _play.PlayScene!.CreateGameObject("Bullet");
        (turret.Target, turret.Speed) = (bullet, 6f);
        turret.Others.Add(bullet);
        _play.Kept.Keep(turret);
        KeptResult result = null!;
        bullet.Destroy();
        _play.Tick(0.1); // gone before Stop
        result = _play.Kept.Apply();
        var kept = Edited("A").GetComponent<Turret>()!;
        Assert.Equal(6f, kept.Speed);
        Assert.Same(Edited("Target"), kept.Target);
        Assert.Equal([Edited("Target"), null], kept.Others);
        Assert.Equal(["Target of 'A'", "Others of 'A'"], result.Lost.Order(StringComparer.Ordinal).Reverse());
        _play.Stop();
    }

    [Fact]
    public void AReferenceToAnObjectKeptToo_Holds()
    {
        Add("A", 1f);
        Start();
        var made = _play.PlayScene!.CreateGameObject("Made");
        var turret = Played("A").GetComponent<Turret>()!;
        turret.Target = made;
        _play.Kept.Keep(turret);
        _play.Kept.Keep(made.Transform);
        _play.Stop();
        Assert.Same(Edited("Made"), Edited("A").GetComponent<Turret>()!.Target);
    }

    [Fact]
    public void InAnotherSceneTheGameWentTo_NothingCanBeKept()
    {
        Add("A", 1f);
        Start();
        _play.RequestLoad("Scenes/Other.brls");
        _play.Tick(0.1);
        Assert.Equal("Other", _play.PlayScene!.Name);
        Assert.False(_play.CanKeep(_play.PlayScene.CreateGameObject("Made")));
        _play.Stop();
        Assert.False(_session.IsDirty);
    }

    [Fact]
    public void AnErrorOutsideTheScripts_EndsOneFrame_AndTheGameGoesOn()
    {
        _session.Scene.CreateGameObject("T").AddComponent<Thrower>();
        Start();
        var thrower = _play.PlayScene!.Find("T")!.GetComponent<Thrower>()!;
        _play.PlayScene.Systems.Add(new Broken());
        _play.Tick(0.05);
        _play.Tick(0.05);
        Assert.True(_play.IsPlaying);
        Assert.True(thrower.Updates >= 2);
        _play.Step(); // a running game is paused, one frame on
        Assert.Equal(PlayState.Paused, _play.State);
        _play.Stop();
    }

    private sealed class Broken : ECS.GameSystem
    {
        public override void Update(ECS.World world, Core.Timing.FrameTime time) => throw new InvalidOperationException("broken system");
    }

    public sealed class Turret : Component
    {
        public float Speed;
        public GameObject? Target;
        public List<GameObject?> Others = [];
    }

    public sealed class Extra : Component
    {
        public int Size;
    }

    public sealed class Thrower : Component
    {
        [DontSerialize]
        public int Updates;

        public override void Update()
        {
            Updates++;
            throw new InvalidOperationException("broken script");
        }
    }
}
