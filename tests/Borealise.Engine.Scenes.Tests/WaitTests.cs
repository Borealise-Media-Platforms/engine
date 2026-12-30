// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.SceneTests;

public class WaitTests
{
    private const float Frame = 0.1f;
    private double _total;
    private long _frames;

    private sealed class Worker : Component
    {
        public List<string> Did { get; } = [];

        public Func<Worker, Task>? Work { get; set; }

        public override async void Start()
        {
            try
            {
                await Work!(this);
                Did.Add("done");
            }
            finally
            {
                Did.Add("finally");
            }
        }
    }

    private void Run(Scene scene, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            var scaled = Frame * scene.TimeScale;
            _total += scaled;
            if (scaled > 0f)
            {
                scene.FixedUpdate(Frame);
            }

            scene.Update(new FrameTime(scaled, Frame, _total, _total, ++_frames));
        }
    }

    private static Worker Make(Scene scene, Func<Worker, Task> work)
    {
        var worker = scene.CreateGameObject("Worker").AddComponent<Worker>();
        worker.Work = work;
        return worker;
    }

    [Fact]
    public void Seconds_StandStillInAPause_AndRealSecondsDoNot()
    {
        var scene = new Scene();
        var game = Make(scene, async w => await Wait.Seconds(w, 0.5f));
        var real = Make(scene, async w => await Wait.RealSeconds(w, 0.5f));
        scene.Start();
        Run(scene, 3);
        scene.TimeScale = 0f;
        Run(scene, 5);
        Assert.Empty(game.Did);
        Assert.Equal(["done", "finally"], real.Did);
        scene.TimeScale = 1f;
        Run(scene, 5);
        Assert.Equal(["done", "finally"], game.Did);
    }

    [Fact]
    public void ADestroyedComponent_EndsTheMethod_AndNobodyHearsOfIt()
    {
        var scene = new Scene();
        var worker = Make(scene, async w => await Wait.Seconds(w, 5f));
        var other = Make(scene, async w => await Wait.Until(w, () => worker.IsDestroyed));
        scene.Start();
        Run(scene, 2);
        worker.GameObject.Destroy();
        Run(scene, 3);
        Assert.Equal(["finally"], worker.Did);
        Assert.Equal(["done", "finally"], other.Did);
        Assert.Equal(0, scene.ScriptExceptionCount);
    }

    [Fact]
    public void Stop_EndsTheMethods_AndNotTheComponent()
    {
        var scene = new Scene();
        var worker = Make(scene, async w =>
        {
            while (true)
            {
                await Wait.NextFrame(w);
                w.Did.Add("frame");
            }
        });
        scene.Start();
        Run(scene, 4);
        Assert.Equal(3, worker.Did.Count); // one a frame, from the one after Start
        Wait.Stop(worker);
        Run(scene, 2);
        Assert.Equal(["frame", "frame", "frame", "finally"], worker.Did);
        Assert.False(worker.IsDestroyed);
    }

    [Fact]
    public void SwitchedOff_ItStands_AndGoesOnLater()
    {
        var scene = new Scene();
        var worker = Make(scene, async w => await Wait.Seconds(w, 0.35f));
        scene.Start();
        Run(scene, 2);
        worker.GameObject.SetActive(false);
        Run(scene, 10);
        Assert.Empty(worker.Did);
        worker.GameObject.SetActive(true);
        Run(scene, 3);
        Assert.Equal(["done", "finally"], worker.Did);
    }

    [Fact]
    public void FixedUpdate_GoesOnInTheNextStep()
    {
        var scene = new Scene();
        var worker = Make(scene, async w =>
        {
            for (var i = 0; i < 2; i++)
            {
                await Wait.FixedUpdate(w);
                w.Did.Add($"{Time.DeltaTime:0.00}");
            }
        });
        scene.Start();
        scene.FixedUpdate(0.02f); // Start runs here
        Assert.Empty(worker.Did);
        scene.FixedUpdate(0.02f);
        Assert.Single(worker.Did);
        Run(scene, 1);
        Assert.Equal(["0.02", "0.10"], worker.Did.Take(2).Select(d => d.Replace(',', '.')));
    }

    [Fact]
    public void AnErrorInTheMethodOrTheCondition_IsReported()
    {
        var scene = new Scene();
        var condition = Make(scene, async w => await Wait.Until(w, () => throw new InvalidOperationException("condition")));
        Make(scene, async w =>
        {
            await Wait.NextFrame(w);
            throw new InvalidOperationException("method");
        });
        scene.Start();
        Run(scene, 5);
        Assert.Equal(["finally"], condition.Did);
        Assert.Equal(["condition", "method"], scene.RecentScriptErrors.Select(e => e.Exception.Message).Order());
    }

    [Fact]
    public void ANewScene_EndsWhatWaits_ExceptOnObjectsThatStay()
    {
        var first = new Scene();
        var stays = Make(first, async w => await Wait.Seconds(w, 0.5f));
        var goes = Make(first, async w => await Wait.Seconds(w, 0.5f));
        first.Start();
        Run(first, 3);
        stays.GameObject.DontDestroyOnLoad();
        stays.GameObject.Destroy(0.6f);
        var second = new Scene();
        first.MovePersistentObjectsTo(second);
        first.Unload();
        Assert.Equal(["finally"], goes.Did);
        second.Start();
        Run(second, 4);
        Assert.Equal(["done", "finally"], stays.Did);
        Assert.False(stays.IsDestroyed);
        Run(second, 3);
        Assert.True(stays.IsDestroyed);
        Assert.Equal(0, first.ScriptExceptionCount + second.ScriptExceptionCount);
    }

    [Fact]
    public void AnAwaitedTween_GoesOnWhenItIsStopped_AndEndsWithItsObject()
    {
        var scene = new Scene();
        var door = scene.CreateGameObject("Door");
        var stopped = Make(scene, async w => await door.Transform.MoveTo(new Vector2(5f, 0f), 9f));
        var ended = Make(scene, async w => await door.Transform.ScaleTo(2f, 9f));
        scene.Start();
        Run(scene, 2);
        door.Transform.MoveTo(new Vector2(0f, 0f), 9f); // takes over
        Run(scene, 2);
        Assert.Equal(["done", "finally"], stopped.Did);
        Assert.Empty(ended.Did);
        door.Destroy();
        Run(scene, 2);
        Assert.Equal(["finally"], ended.Did);
        Assert.Equal(0, scene.ScriptExceptionCount);
    }

    [Fact]
    public void DestroyLater_CountsTheTimeOfTheGame()
    {
        var scene = new Scene();
        var spark = scene.CreateGameObject("Spark");
        var part = scene.CreateGameObject("Lamp").AddComponent<Worker>();
        part.Work = _ => Task.CompletedTask;
        scene.Start();
        spark.Destroy(0.5f);
        part.Destroy(0.2f);
        spark.SetActive(false);
        scene.TimeScale = 0f;
        Run(scene, 9);
        Assert.False(part.IsDestroyed);
        scene.TimeScale = 1f;
        Run(scene, 3);
        Assert.Equal((true, false), (part.IsDestroyed, spark.IsDestroyed));
        Run(scene, 3);
        Assert.True(spark.IsDestroyed);
        Assert.False(part.GameObject.IsDestroyed);
    }

    [Fact]
    public void TimeSinceSceneStart_BeginsAnewWithEachScene()
    {
        float game = 0f, scene2 = 0f;
        var first = new Scene();
        first.Start();
        Run(first, 5);
        var second = new Scene();
        Make(second, async w =>
        {
            await Wait.Seconds(w, 0.2f);
            (game, scene2) = (Time.TimeSinceStart, Time.TimeSinceSceneStart);
        });
        second.Start();
        Run(second, 5);
        Assert.Equal(0.3f, scene2, 0.001f);
        Assert.Equal(0.8f, game, 0.001f);
    }
}
