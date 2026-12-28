// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Scenes.Tests;

public class SpriteAnimationTests
{
    private static readonly Guid Sheet = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly AssetRef Walk = new(Guid.Parse("bbbbbbbb-0000-4000-8000-000000000001"));
    private static readonly AssetRef Jump = new(Guid.Parse("bbbbbbbb-0000-4000-8000-000000000002"));

    private static string ClipJson(string frames, float rate, bool loop) =>
        $$"""{ "schemaVersion": 1, "texture": "asset:{{Sheet}}", "frameWidth": 16, "frameHeight": 8, "columns": 3, "frames": [{{frames}}], "frameRate": {{rate}}, "loop": {{(loop ? "true" : "false")}} }""";

    private sealed class Clips : ITextAssetReader
    {
        public int Reads { get; private set; }

        public string ReadText(AssetRef asset, string assetType)
        {
            Assert.Equal(AssetTypes.Animation, assetType);
            Reads++;
            return asset == Walk ? ClipJson("0, 1, 2, 3", 10, loop: true)
                : asset == Jump ? ClipJson("4, 5", 4, loop: false)
                : throw new InvalidOperationException($"{asset} is not an Animation asset in this project.");
        }
    }

    [Fact]
    public void Clip_ComputesGridRectsAndFrames()
    {
        var clip = SpriteAnimationClip.Parse(ClipJson("0, 1, 2, 3, 3", 10, loop: true), "walk.brlsanim");
        Assert.Equal(Sheet, clip.Texture);
        Assert.Equal(new Rect(32, 0, 16, 8), clip.FrameRect(2));
        Assert.Equal(new Rect(0, 8, 16, 8), clip.FrameRect(3)); // sheet index 3 wraps to row 1
        Assert.Equal(0.5f, clip.Duration, 5);
        Assert.Equal(1, clip.FrameAt(0.15f));
        Assert.Equal(0, clip.FrameAt(0.5f)); // looped

        var once = SpriteAnimationClip.Parse(ClipJson("0, 1", 10, loop: false), "once.brlsanim");
        Assert.Equal(1, once.FrameAt(5f));
    }

    private static string Rich(string more, bool loop = true) =>
        $$"""{ "schemaVersion": 1, "texture": "asset:{{Sheet}}", "frameWidth": 16, "frameHeight": 8, "columns": 3, "frames": [0, 1, 2], "frameRate": 10, "loop": {{(loop ? "true" : "false")}}, {{more}} }""";

    [Fact]
    public void AClip_GoesThereAndBack_WithTimesOfSingleFrames()
    {
        var clip = SpriteAnimationClip.Parse(Rich(""" "pingPong": true, "durations": { "1": 0.3 }, "margin": 1, "spacing": 2 """), "a.brlsanim");
        Assert.Equal(0.8f, clip.Duration, 4); // 0 1 2 1
        Assert.Equal((0, 1, 1), (clip.FrameAt(0.05f), clip.FrameAt(0.15f), clip.FrameAt(0.35f)));
        Assert.Equal((2, 1, 0), (clip.FrameAt(0.45f), clip.FrameAt(0.75f), clip.FrameAt(0.85f)));
        Assert.Equal((5L, 1), (clip.StepAt(0.95f), clip.FrameOfStep(5)));
        Assert.Equal(new Rect(19, 1, 16, 8), clip.FrameRect(1));

        var once = SpriteAnimationClip.Parse(Rich(""" "pingPong": true """, loop: false), "b.brlsanim");
        Assert.Equal((0.5f, 0), (once.Duration, once.FrameAt(9f))); // 0 1 2 1 0, and stays
        Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse(Rich(""" "durations": { "3": 1 } """), "c.brlsanim"));
        Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse(Rich(""" "pivots": { "1": [0] } """), "d.brlsanim"));
        Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse(Rich(""" "events": { "1": { "value": 2 } } """), "e.brlsanim"));
    }

    private sealed class Files(Dictionary<Guid, string> texts) : ITextAssetReader
    {
        public int Revision { get; private set; }

        public string ReadText(AssetRef asset, string assetType) => texts[asset.Guid];

        public void Write(AssetRef asset, string text) => (texts[asset.Guid], Revision) = (text, Revision + 1);
    }

    private sealed class Ears : Component, IAnimationEvents
    {
        public List<AnimationEvent> Heard { get; } = [];

        public void OnAnimationEvent(AnimationEvent said) => Heard.Add(said);
    }

    [Fact]
    public void Frames_SayValues_AndHoldThePictureWhereTheyWant()
    {
        var files = new Files(new() { [Walk.Guid] = Rich(""" "events": { "1": { "name": "hit", "value": 2.5 }, "2": "step" }, "pivots": { "1": [0.25, 0] } """), [Jump.Guid] = ClipJson("4, 5", 10, loop: true) });
        var scene = new Scene { TextAssets = files, RethrowScriptExceptions = true };
        var go = scene.CreateGameObject("Hero");
        var sprite = go.AddComponent<SpriteRenderer>();
        sprite.Pivot = new Vector2(0.5f, 0.1f);
        var animator = go.AddComponent<SpriteAnimator>();
        animator.Clip = Walk;
        var ears = go.AddComponent<Ears>();
        scene.Start();

        Frames(scene, 1, 0.15f);
        Assert.Equal((new AnimationEvent("hit", "2.5"), 2.5f), (ears.Heard.Single(), ears.Heard[0].Number));
        Assert.Equal(new Vector2(0.25f, 0f), sprite.Pivot);
        sprite.FlipX = true;
        Frames(scene, 1, 0.01f);
        Assert.Equal(new Vector2(0.75f, 0f), sprite.Pivot); // the same spot of the picture
        Frames(scene, 1, 0.1f);
        Assert.Equal(["hit", "step"], ears.Heard.Select(e => e.Name));
        Assert.Equal(new Vector2(0.5f, 0.1f), sprite.Pivot); // its own again

        files.Write(Walk, ClipJson("4", 10, loop: true)); // edited while the game runs
        Frames(scene, 1, 0.01f);
        Assert.Equal(new Rect(16, 8, 16, 8), sprite.SourceRect);

        files.Write(Walk, Rich(""" "events": { "1": "x" } """));
        animator.Speed = -1f;
        animator.Play(Walk, restart: true);
        Frames(scene, 1, 0.05f);
        Assert.Equal(2, animator.Frame); // backwards from the end
    }

    [Fact]
    public void AController_ShowsTheClipOfItsState_AndOneLineOfCodeChangesIt()
    {
        var controllerFile = new AssetRef(Guid.Parse("bbbbbbbb-0000-4000-8000-000000000003"));
        var controllerJson = $$"""
            { "schemaVersion": 1, "parameters": { "running": { "type": "bool" }, "jump": { "type": "trigger" } },
              "states": [ { "name": "Idle", "clip": "" }, { "name": "Run", "clip": "{{Walk}}", "speed": 2 }, { "name": "Jump", "clip": "{{Walk}}", "loop": false } ],
              "transitions": [
                { "from": "Idle", "to": "Run", "conditions": [ { "parameter": "running", "is": true } ] },
                { "from": "*", "to": "Jump", "conditions": [ { "parameter": "jump" } ] },
                { "from": "Jump", "to": "Idle", "exitTime": 1 } ] }
            """;
        Assert.Equal([Walk.Guid], AnimatorControllerDefinition.Parse(controllerJson, "hero").SpriteClips);
        var scene = new Scene { TextAssets = new Files(new() { [Walk.Guid] = ClipJson("0, 1, 2, 3", 10, loop: true), [controllerFile.Guid] = controllerJson }), RethrowScriptExceptions = true };
        var go = scene.CreateGameObject("Hero");
        go.AddComponent<SpriteRenderer>();
        var animator = go.AddComponent<SpriteAnimator>();
        animator.Clip = Jump; // not played: the states say what is
        var controller = go.AddComponent<SpriteAnimatorController>();
        controller.Controller = controllerFile;
        var changes = new List<string>();
        controller.StateChanged += (_, from, to) => changes.Add($"{from ?? "-"}>{to}");
        scene.Start();
        Frames(scene, 1, 0.01f);
        Assert.Equal(("Idle", false), (controller.CurrentState, animator.IsPlaying));

        go.GetComponent<SpriteAnimatorController>()!.SetBool("running", true);
        Frames(scene, 1, 0.01f);
        Assert.Equal(("Run", Walk, 2f, true), (controller.CurrentState, animator.CurrentClip, animator.Speed, animator.IsLooping));

        controller.SetBool("running", false);
        controller.SetTrigger("jump");
        Frames(scene, 1, 0.01f);
        Assert.False(animator.IsLooping);
        Frames(scene, 1, 0.3f);
        Assert.Equal("Jump", controller.CurrentState);
        Frames(scene, 2, 0.1f);
        Assert.Equal("Idle", controller.CurrentState);
        Assert.Equal((false, 3), (animator.IsPlaying, animator.Frame)); // stopped at its end though the clip loops
        Assert.Equal(["->Idle", "Idle>Run", "Run>Jump", "Jump>Idle"], changes);

        var serializer = new SceneSerializer(TestRegistry.Create());
        Assert.Equal(controllerFile, serializer.Deserialize(serializer.Serialize(scene)).Scene.Find("Hero")!.GetComponent<SpriteAnimatorController>()!.Controller);
    }

    [Fact]
    public void InvalidClip_ReportsEveryProblem()
    {
        var ex = Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse(
            """{ "schemaVersion": 1, "texture": "tex.png", "frameWidth": 0, "frameHeight": 8, "frames": [1, -2], "frameRate": 0 }""", "bad.brlsanim"));
        Assert.Equal(["texture", "frameWidth", "frameRate", "frames[1]"], ex.Diagnostics.Select(d => d.Path));
    }

    [Fact]
    public void Animator_DrivesTheSpriteRenderer_AndSwitchesClips()
    {
        var clips = new Clips();
        var scene = new Scene { TextAssets = clips, RethrowScriptExceptions = true };
        var go = scene.CreateGameObject("Hero");
        var sprite = go.AddComponent<SpriteRenderer>();
        var animator = go.AddComponent<SpriteAnimator>();
        animator.Clip = Walk;
        var finished = 0;
        animator.Finished += _ => finished++;
        scene.Start();

        Frames(scene, 1, 0.05f); // Start + first update
        Assert.Equal(new AssetRef(Sheet), sprite.Texture);
        Assert.Equal(new Rect(0, 0, 16, 8), sprite.SourceRect);
        Frames(scene, 2, 0.05f);
        Assert.Equal(1, animator.Frame);
        Assert.Equal(new Rect(16, 0, 16, 8), sprite.SourceRect);

        animator.Play(Walk); // already playing: keeps its progress
        Assert.Equal(1, animator.Frame);

        animator.Play(Jump);
        Frames(scene, 3, 0.2f); // 0.6 s > 0.5 s clip
        Assert.False(animator.IsPlaying);
        Assert.Equal(1, finished);
        Assert.Equal(new Rect(32, 8, 16, 8), sprite.SourceRect); // last frame (sheet index 5) stays
        Frames(scene, 2, 0.2f);
        Assert.Equal(1, finished);
        Assert.Equal(2, clips.Reads); // parsed once per clip
    }

    [Fact]
    public void MissingClip_IsLogged_AndChangesNothing()
    {
        var scene = new Scene { TextAssets = new Clips() };
        var go = scene.CreateGameObject("Hero");
        var sprite = go.AddComponent<SpriteRenderer>();
        var animator = go.AddComponent<SpriteAnimator>();
        animator.Clip = new AssetRef(Guid.NewGuid());
        scene.Start();
        Frames(scene, 2, 0.1f);
        Assert.False(animator.IsPlaying);
        Assert.True(sprite.Texture.IsNone);
    }

    [Fact]
    public void SourceRectAndAnimatorSettings_SurviveSerialization()
    {
        var scene = new Scene();
        var go = scene.CreateGameObject("Hero");
        go.AddComponent<SpriteRenderer>().SourceRect = new Rect(16, 0, 16, 16);
        var animator = go.AddComponent<SpriteAnimator>();
        (animator.Clip, animator.Speed, animator.PlayOnStart) = (Walk, 2f, false);
        var serializer = new SceneSerializer(TestRegistry.Create());

        var copy = serializer.Deserialize(serializer.Serialize(scene)).Scene.Find("Hero")!;
        Assert.Equal(new Rect(16, 0, 16, 16), copy.GetComponent<SpriteRenderer>()!.SourceRect);
        var a = copy.GetComponent<SpriteAnimator>()!;
        Assert.Equal((Walk, 2f, false), (a.Clip, a.Speed, a.PlayOnStart));
    }

    private static int _frame;

    private static void Frames(Scene scene, int count, float dt)
    {
        for (var i = 0; i < count; i++)
        {
            _frame++;
            scene.Update(new FrameTime(dt, dt, _frame * dt, _frame * dt, _frame));
        }
    }

    [Fact]
    public void MaterialDefinitions_ParseUniformsAndRejectMistakes()
    {
        var shader = Guid.NewGuid();
        var material = MaterialDefinition.Parse($$"""{ "schemaVersion": 1, "shader": "asset:{{shader}}", "blend": "Additive", "uniforms": { "uTint": [1, 0.5, 0, 1], "uSpeed": 2, "uOffset": [1, 2] } }""", "glow.brlsmat");
        Assert.Equal((shader, "Additive"), (material.Shader!.Value, material.Blend));
        Assert.Equal([1f, 0.5f, 0f, 1f], material.Uniforms["uTint"]);
        Assert.Equal([2f], material.Uniforms["uSpeed"]);
        Assert.Null(MaterialDefinition.Parse("""{ "schemaVersion": 1 }""", "default.brlsmat").Shader);
        Assert.Throws<SerializationException>(() => MaterialDefinition.Parse("{}", "unversioned.brlsmat"));
        Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse("{}", "unversioned.brlsanim"));
        Assert.Throws<SerializationException>(() => SpriteAnimationClip.Parse("[1, 2]", "array.brlsanim"));

        var ex = Assert.Throws<SerializationException>(() => MaterialDefinition.Parse(
            """{ "schemaVersion": 1, "shader": "glow.frag", "blend": "Screen", "uniforms": { "uTime": 1, "bad name": 1, "uThree": [1, 2, 3] } }""", "bad.brlsmat"));
        Assert.Equal(["shader", "blend", "properties.uTime", "properties.bad name", "properties.uThree"], ex.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Path));
    }
}
