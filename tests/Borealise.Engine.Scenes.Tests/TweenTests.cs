// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Xunit;

namespace Borealise.Engine.Scenes.Tests;

public sealed class TweenTests
{
    private readonly Scene _scene = new() { RethrowScriptExceptions = true };
    private long _frame;

    private void Run(float seconds)
    {
        for (var i = 0; i < Math.Round(seconds * 100); i++)
        {
            _frame++;
            _scene.Update(new FrameTime(0.01f * _scene.TimeScale, 0.01f, _frame * 0.01f, _frame * 0.01f, _frame));
        }
    }

    private sealed class Door : Component
    {
        public List<string> Did { get; } = [];

        public override async void Start()
        {
            await Transform.MoveTo(new Vector2(4f, 0f), 0.5f, Ease.Linear);
            Did.Add($"there {Transform.Position.X}");
            await Transform.ScaleTo(2f, 0.2f);
            Did.Add($"large {Transform.LocalScale.X}");
        }
    }

    [Fact]
    public void OneAfterTheOther_IsOneLineAfterTheOther()
    {
        var door = _scene.CreateGameObject("Door").AddComponent<Door>();
        _scene.Start();
        Run(0.26f);
        Assert.InRange(door.Transform.Position.X, 1.9f, 2.2f);
        Run(0.3f);
        Assert.Equal(["there 4"], door.Did);
        Run(0.3f);
        Assert.Equal(["there 4", "large 2"], door.Did);
    }

    [Fact]
    public void ANewOneTakesOver_LoopsTurnBack_AndADestroyedObjectEndsThem()
    {
        var thing = _scene.CreateGameObject("Thing");
        _scene.Start();
        var first = thing.Transform.MoveTo(new Vector2(10f, 0f), 1f, Ease.Linear);
        Run(0.5f);
        var second = thing.Transform.MoveTo(new Vector2(0f, 0f), 0.5f, Ease.Linear);
        Run(0.6f);
        Assert.False(first.IsRunning);
        Assert.False(second.IsRunning);
        Assert.Equal(0f, thing.Transform.Position.X);

        var ended = false;
        thing.Transform.MoveBy(new Vector2(1f, 0f), 0.1f, Ease.Linear).Loop(2).Then(() => ended = true);
        Run(0.1f);
        Assert.InRange(thing.Transform.Position.X, 0.8f, 1f);
        Run(0.15f);
        Assert.True(ended);
        Assert.InRange(thing.Transform.Position.X, -0.001f, 0.001f); // and back

        _scene.TimeScale = 0f;
        var paused = thing.Transform.ScaleTo(3f, 0.1f);
        var menu = thing.Transform.TurnBy(90f, 0.1f).WhilePaused();
        Run(0.2f);
        Assert.Equal((true, false), (paused.IsRunning, menu.IsRunning));
        _scene.TimeScale = 1f;
        thing.Destroy();
        Run(0.02f);
        Assert.False(paused.IsRunning);
    }

    [Theory]
    [MemberData(nameof(Eases))]
    public void EveryEase_BeginsAtZeroAndEndsAtOne(Ease ease)
    {
        Assert.InRange(Tween.At(ease, 0f), -0.001f, 0.001f);
        Assert.InRange(Tween.At(ease, 1f), 0.999f, 1.001f);
        Assert.InRange(Tween.At(ease, 0.5f), 0.05f, 1.2f);
    }

    public static TheoryData<Ease> Eases => [.. Enum.GetValues<Ease>()];

    private sealed class Target : ITextAssetReader
    {
        public string ReadText(AssetRef asset, string type) => """{ "schemaVersion": 1, "texture": "asset:7e000000-0000-4000-8000-0000000000aa", "frameWidth": 16, "frameHeight": 16, "columns": 4, "frames": [0, 1, 2], "frameRate": 10, "loop": true, "events": { "1": "step" } }""";
    }

    private sealed class Listener : Component, IAnimationEvents
    {
        public int Steps { get; private set; }

        public void OnAnimationEvent(string name) => Steps += name == "step" ? 1 : 0;
    }

    [Fact]
    public void AnAnimationsEvent_IsToldOnceARound_AlsoAfterALongFrame()
    {
        _scene.TextAssets = new Target();
        var walker = _scene.CreateGameObject("Walker");
        walker.AddComponent<SpriteRenderer>();
        walker.AddComponent<SpriteAnimator>().Clip = new AssetRef(Guid.NewGuid());
        var heard = walker.AddComponent<Listener>();
        _scene.Start();
        Run(0.92f); // three rounds of 0.3 s
        Assert.Equal(3, heard.Steps);
        _scene.Update(new FrameTime(0.3f, 0.3f, 2f, 2f, ++_frame));
        Assert.Equal(4, heard.Steps);
        Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse(new Target().ReadText(default, "").Replace("\"1\"", "\"7\"", StringComparison.Ordinal), "clip"));
    }

    [Fact]
    public void TheCamera_FollowsWithinTheLevel_AndZonesHaveTheirOwnView()
    {
        var hero = _scene.CreateGameObject("Hero");
        var camera = _scene.CreateGameObject("Camera").AddComponent<Camera>();
        (camera.OrthographicSize, camera.ViewportSize) = (5f, new Vector2(1600f, 900f));
        var follow = camera.GameObject.AddComponent<CameraFollow2D>();
        (follow.Target, follow.Max) = (hero, new Vector2(60f, 20f));
        var zone = _scene.CreateGameObject("Boss room").AddComponent<CameraZone2D>();
        zone.Transform.Position = new Vector3(50f, 10f, 0f);
        (zone.Size, zone.ViewSize) = (new Vector2(16f, 9f), 4.5f);
        _scene.Start();
        Run(0.02f);
        Assert.InRange(camera.Transform.Position.X, 8.88f, 8.89f); // the corner, at once
        Assert.Equal(5f, camera.Transform.Position.Y);
        hero.Transform.Position = new Vector3(30f, 10f, 0f);
        Run(0.05f);
        Assert.InRange(camera.Transform.Position.X, 10f, 20f); // on its way
        Run(3f);
        Assert.InRange(camera.Transform.Position.X, 29.9f, 30.1f);
        hero.Transform.Position = new Vector3(44f, 8f, 0f);
        Run(3f);
        Assert.InRange(camera.Transform.Position.X, 49.9f, 50.1f);
        Assert.InRange(camera.OrthographicSize, 4.49f, 4.51f);

        var friend = _scene.CreateGameObject("Friend");
        friend.Transform.Position = new Vector3(4f, 10f, 0f);
        (follow.Others, follow.Max, zone.Enabled) = ([friend], follow.Min, false);
        Run(4f);
        Assert.InRange(camera.Transform.Position.X, 23.9f, 24.1f); // between the two
        Assert.True(camera.HalfExtents.X > 20f);
        follow.ShakeView(1f, 0.2f);
        var at = camera.Transform.Position;
        Run(0.02f);
        Assert.NotEqual(at, camera.Transform.Position);
        Run(1f);
        Assert.InRange(Vector3.Distance(at, camera.Transform.Position), 0f, 0.05f);
    }

    [Fact]
    public void Shakes_ComeBackToWhereItStood_AlsoOneAfterTheOther_AndWhileItMoves()
    {
        var thing = _scene.CreateGameObject("Thing");
        thing.Transform.Position = new Vector3(3f, 1f, 0f);
        _scene.Start();
        thing.Transform.Shake(2f, 0.5f);
        Run(0.2f);
        thing.Transform.Shake(2f, 0.5f); // hit again while it still shakes
        Run(0.2f);
        thing.Transform.Position += new Vector3(1f, 0f, 0f); // and it walks on
        Run(0.5f);
        Assert.Equal(4f, thing.Transform.Position.X, 3);
        Assert.Equal(1f, thing.Transform.Position.Y, 3);

        var move = thing.Transform.MoveTo(new Vector2(10f, 1f), 0.5f, Ease.Linear);
        thing.Transform.Shake(2f, 0.2f);
        Run(0.1f);
        thing.StopTweens();
        Assert.False(move.IsRunning);
        Assert.Equal(1f, thing.Transform.Position.Y, 3); // a stopped shake leaves nothing behind
    }

    [Fact]
    public void AMotionWithoutCode_RidesWithItsParent_AndStopsWhenSwitchedOff()
    {
        var ferry = _scene.CreateGameObject("Ferry");
        var coin = _scene.CreateGameObject("Coin", ferry.Transform);
        ferry.Transform.LocalScale = new Vector3(2f, 2f, 1f);
        var motion = coin.AddComponent<TweenMotion>();
        (motion.Move, motion.Seconds, motion.Ease, motion.Repeat) = (new Vector3(0f, 4f, 0f), 1f, Ease.Linear, false);
        _scene.Start();
        Run(0.5f);
        ferry.Transform.Position = new Vector3(100f, 0f, 0f);
        Run(0.01f);
        Assert.Equal(100f, coin.Transform.Position.X, 3);
        motion.Enabled = false;
        var y = coin.Transform.Position.Y;
        Assert.InRange(y, 1.9f, 2.2f);
        Run(1f);
        Assert.Equal(y, coin.Transform.Position.Y, 3);
        motion.Enabled = true;
        Run(1f);
        Assert.Equal(4f, coin.Transform.Position.Y, 3);
    }

    [Fact]
    public void LookingAhead_IsAsFar_WhenTheHeroMovesOnlyEveryThirdFrame()
    {
        var hero = _scene.CreateGameObject("Hero");
        var follow = _scene.CreateGameObject("Camera").AddComponent<Camera>().GameObject.AddComponent<CameraFollow2D>();
        (follow.Target, follow.LookAhead, follow.Sharpness) = (hero, 3f, 0f);
        _scene.Start();
        for (var i = 0; i < 1080; i++)
        {
            hero.Transform.Position += new Vector3(i % 3 == 0 ? 0.1f : 0f, 0f, 0f); // physics at 60, a screen at 180
            Run(1f / 180f);
        }

        Assert.InRange(follow.Transform.Position.X - hero.Transform.Position.X, 2.9f, 3.01f);
    }

    private sealed class Curtain : Component
    {
        public float Dark { get; private set; }

        public List<string> Did { get; } = [];

        public Action Load { get; set; } = () => { };

        public override async void Start()
        {
            DontDestroyOnLoad(this);
            await GameObject.Change("fade", 0.1f, t => Dark = t, Ease.Linear);
            Did.Add("dark");
            Load();
            await GameObject.Change("fade", 0.1f, t => Dark = 1f - t, Ease.Linear);
            Did.Add("light");
        }
    }

    [Fact]
    public void ACurtainThatStaysForTheNextScene_OpensThere()
    {
        var next = new Scene { RethrowScriptExceptions = true };
        var load = false;
        var curtain = _scene.CreateGameObject("Curtain").AddComponent<Curtain>();
        curtain.Load = () => load = true;
        _scene.Start();
        var spin = curtain.Transform.TurnBy(90f, 1f, Ease.Linear);
        for (var i = 0; i < 50; i++)
        {
            var scene = curtain.GameObject.Scene;
            scene.Update(new FrameTime(0.01f, 0.01f, i * 0.01f, i * 0.01f, i));
            if (load && scene == _scene)
            {
                _scene.MovePersistentObjectsTo(next); // as the host does it, between two frames
                _scene.Unload();
                next.Start();
            }
        }

        Assert.Equal(["dark", "light"], curtain.Did);
        Assert.Equal(0f, curtain.Dark);
        Assert.InRange(curtain.Transform.Rotation2D, 40f, 50f); // goes on where it was
        Assert.True(spin.IsRunning);
        curtain.GameObject.StopTweens();
        Assert.False(spin.IsRunning);
    }
}
