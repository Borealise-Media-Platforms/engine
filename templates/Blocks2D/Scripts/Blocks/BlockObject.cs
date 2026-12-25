using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Blocks;

/// <summary>
/// What stands under every object made of blocks. The Blocks page writes this file again whenever the engine has a newer one: put your own
/// code into scripts of your own, and give a method <c>[Block("...")]</c> to use it as a block.
/// </summary>
public abstract class BlockObject : Component, ICollisionHandler2D, ITriggerHandler2D, IAnimationEvents
{
    private static readonly Dictionary<string, float> Numbers = [];
    private static readonly Dictionary<string, string> Texts = [];
    private static readonly List<BlockObject> All = [];
    private static readonly Dictionary<string, Label> Written = [];
    private static UIContext? s_screen;
    private static float s_timer;

    private readonly List<(float At, TaskCompletionSource Done)> _waits = [];
    private readonly HashSet<int> _true = [];
    private readonly Dictionary<int, float> _next = [];
    private readonly HashSet<GameObject> _touching = [];
    private float _clock;

    protected int Run { get; private set; }

    public override void OnEnable() => All.Add(this);

    public override void OnDisable() => All.Remove(this);

    public override void Start() => Begin();

    public override void Update()
    {
        _clock += Time.DeltaTime;
        for (var i = _waits.Count - 1; i >= 0; i--)
        {
            if (i < _waits.Count && _waits[i].At <= _clock)
            {
                var done = _waits[i].Done;
                _waits.RemoveAt(i);
                done.TrySetResult();
            }
        }

        _touching.RemoveWhere(o => o.IsDestroyed);
        Frame();
    }

    // ---- what the blocks of one object say

    protected virtual void Begin()
    {
    }

    protected virtual void Frame()
    {
    }

    protected virtual void Touched(GameObject other)
    {
    }

    protected virtual void Parted(GameObject other)
    {
    }

    protected virtual void Heard(string message, GameObject? sender)
    {
    }

    protected virtual void Named(string frame)
    {
    }

    public void OnCollisionEnter2D(Collision2D collision) => Touch(collision.GameObject);

    public void OnCollisionExit2D(Collision2D collision) => Part(collision.GameObject);

    public void OnTriggerEnter2D(Collider2D other) => Touch(other.GameObject);

    public void OnTriggerExit2D(Collider2D other) => Part(other.GameObject);

    public void OnAnimationEvent(string name) => Named(name);

    private void Touch(GameObject other)
    {
        if (_touching.Add(other))
        {
            Touched(other);
        }
    }

    private void Part(GameObject other)
    {
        if (_touching.Remove(other) && !IsDestroyed)
        {
            Parted(other);
        }
    }

    // ---- order

    /// <summary>In the game's time: it stands while the game is paused. An object that goes takes what waits with it.</summary>
    protected Task Wait(float seconds)
    {
        var done = new TaskCompletionSource();
        _waits.Add((_clock + MathF.Max(seconds, 0f), done));
        return done.Task;
    }

    protected Task NextFrame() => Wait(0f);

    protected void StopAll() => Run++;

    /// <summary>True once each time the condition becomes true.</summary>
    protected bool Became(int which, bool now) => now ? _true.Add(which) : _true.Remove(which) && false;

    protected bool Every(int which, float seconds)
    {
        if (_clock < _next.GetValueOrDefault(which))
        {
            return false;
        }

        _next[which] = _clock + MathF.Max(seconds, 0.01f);
        return true;
    }

    protected void Send(string message)
    {
        foreach (var one in All.ToArray())
        {
            if (!one.IsDestroyed)
            {
                one.Heard(message, GameObject);
            }
        }
    }

    // ---- objects

    protected GameObject? Object(string name) => GameObject.Scene.Find(name);

    protected static bool Is(GameObject? thing) => thing is { IsDestroyed: false };

    /// <summary>Whether it is called that, or came from the prefab of that name.</summary>
    protected static bool Called(GameObject? thing, string name) => thing is not null && (thing.Name == name || (thing.Name.StartsWith(name + " ", StringComparison.Ordinal) && thing.Name[(name.Length + 1)..].All(c => char.IsDigit(c) || c is '(' or ')')));

    protected GameObject? Nearest(string name) => GameObject.Scene.GameObjects.Where(o => o != GameObject && o.ActiveInHierarchy && Called(o, name)).MinBy(o => Distance(GameObject, o));

    protected float Count(string name) => GameObject.Scene.GameObjects.Count(o => o.ActiveInHierarchy && !o.IsDestroyed && Called(o, name));

    protected bool Touching(GameObject? thing, string name) => thing == GameObject ? _touching.Any(o => Called(o, name)) : thing?.GetComponent<BlockObject>() is { } other && other._touching.Any(o => Called(o, name));

    protected static float Distance(GameObject? a, GameObject? b) => a is null || b is null ? 99999f : Vector2.Distance((Vector2)a.Transform.Position, (Vector2)b.Transform.Position);

    /// <summary>Degrees: 0 to the right, 90 up.</summary>
    protected static float Direction(GameObject? from, GameObject? to) => from is null || to is null ? 0f : Angle((Vector2)(to.Transform.Position - from.Transform.Position));

    protected static float Angle(Vector2 way) => MathF.Atan2(way.Y, way.X) * Mathf.Rad2Deg;

    protected static Vector2 Way(float degrees) => new(MathF.Cos(degrees * Mathf.Deg2Rad), MathF.Sin(degrees * Mathf.Deg2Rad));

    protected GameObject? Make(string prefab, float x, float y) => Guid.TryParse(prefab, out var id) ? Prefab.Instantiate(new AssetRef(id), new Vector3(x, y, 0f)) : null;

    protected static void Remove(GameObject? thing) => thing?.Destroy();

    protected static float X(GameObject? thing) => thing?.Transform.Position.X ?? 0f;

    protected static float Y(GameObject? thing) => thing?.Transform.Position.Y ?? 0f;

    protected static void Place(GameObject? thing, float x, float y)
    {
        if (thing is not null)
        {
            thing.Transform.Position = new Vector3(x, y, thing.Transform.Position.Z);
        }
    }

    protected static async Task Glide(GameObject? thing, float x, float y, float seconds)
    {
        if (thing is not null)
        {
            await thing.Transform.MoveTo(new Vector2(x, y), seconds, Ease.InOut);
        }
    }

    protected static void Step(GameObject? thing, float cells) => Place(thing, X(thing) + (Way(Turned(thing)).X * cells), Y(thing) + (Way(Turned(thing)).Y * cells));

    protected static float Turned(GameObject? thing) => thing?.Transform.Rotation2D ?? 0f;

    protected static void Turn(GameObject? thing, float degrees)
    {
        if (thing is not null)
        {
            thing.Transform.Rotation2D = degrees;
        }
    }

    protected static void Size(GameObject? thing, float percent)
    {
        if (thing is not null)
        {
            thing.Transform.LocalScale = Vector3.One * (percent / 100f);
        }
    }

    protected static void Shown(GameObject? thing, bool shown)
    {
        if (thing?.GetComponent<SpriteRenderer>() is { } sprite)
        {
            sprite.Enabled = shown;
        }
    }

    protected static void Paint(GameObject? thing, string color)
    {
        if (thing?.GetComponent<SpriteRenderer>() is { } sprite && Rgb(color) is { } to)
        {
            sprite.Color = to with { A = sprite.Color.A };
        }
    }

    /// <summary>An effect goes to a strength, at once or in time. One that was not there begins at nothing.</summary>
    protected static void Effect(GameObject? thing, string kind, float percent, float seconds)
    {
        if (thing is { IsDestroyed: false } && Enum.TryParse<SpriteEffectKind>(kind, out var which))
        {
            thing.EffectTo(which, Math.Clamp(percent / 100f, 0f, 1f), MathF.Max(seconds, 0f));
        }
    }

    protected static void EffectColor(GameObject? thing, string kind, string color)
    {
        if (Rgb(color) is { } to && Enum.TryParse<SpriteEffectKind>(kind, out var which) && thing?.GetComponent<SpriteEffect>()?.Find(which) is { } effect)
        {
            effect.Color = to;
        }
    }

    private static Color? Rgb(string color) => int.TryParse(color.TrimStart('#'), System.Globalization.NumberStyles.HexNumber, null, out var rgb) ? new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f) : null;

    protected static void Seen(GameObject? thing, float percent, float seconds) => thing?.GetComponent<SpriteRenderer>()?.FadeTo(Math.Clamp(percent / 100f, 0f, 1f), seconds);

    protected static void Flip(GameObject? thing, bool left)
    {
        if (thing?.GetComponent<SpriteRenderer>() is { } sprite)
        {
            sprite.FlipX = left;
        }
    }

    protected static void Picture(GameObject? thing, string texture)
    {
        if (thing?.GetComponent<SpriteRenderer>() is { } sprite && Guid.TryParse(texture, out var id))
        {
            sprite.Texture = new AssetRef(id);
        }
    }

    protected static void Animate(GameObject? thing, string clip)
    {
        if (Guid.TryParse(clip, out var id))
        {
            thing?.GetComponent<SpriteAnimator>()?.Play(new AssetRef(id));
        }
    }

    // ---- physics

    protected static Rigidbody2D? Body(GameObject? thing) => thing?.GetComponent<Rigidbody2D>();

    protected static void Speed(GameObject? thing, float? x, float? y)
    {
        if (Body(thing) is { } body)
        {
            body.Velocity = new Vector2(x ?? body.Velocity.X, y ?? body.Velocity.Y);
        }
    }

    protected static void Fly(GameObject? thing, float degrees, float speed) => Speed(thing, Way(degrees).X * speed, Way(degrees).Y * speed);

    /// <summary>Whether something it can stand on is under it.</summary>
    protected static bool OnGround(GameObject? thing)
    {
        if (thing is null)
        {
            return false;
        }

        var at = (Vector2)thing.Transform.Position;
        var half = thing.GetComponent<BoxCollider2D>() is { } box ? box.Size * 0.5f : thing.GetComponent<CircleCollider2D>() is { } circle ? new Vector2(circle.Radius, circle.Radius) : new Vector2(0.5f, 0.5f);
        return new[] { -0.8f, 0f, 0.8f }.Any(side => Physics2D.Raycast(at + new Vector2(half.X * side, 0f), new Vector2(0f, -1f), half.Y + 0.08f) is not null);
    }

    protected static void Chase(GameObject? thing, GameObject? target, float speed)
    {
        if (thing is null)
        {
            return;
        }

        var agent = thing.GetComponent<Agent2D>() ?? thing.AddComponent<Agent2D>();
        (agent.Task, agent.Target, agent.Speed, agent.Sight) = (target is null ? AgentTask.Wait : AgentTask.Chase, target, speed, 1000f);
    }

    protected static void Follow(GameObject? thing)
    {
        if (SceneManager.ActiveScene.MainCamera is { } camera)
        {
            (camera.GetComponent<CameraFollow2D>() ?? camera.GameObject.AddComponent<CameraFollow2D>()).Target = thing;
        }
    }

    // ---- the player's hands

    protected static bool Key(string name) => (Enum.TryParse<Key>(name, out var key) && Input.GetKey(key)) || (Pad(name) is { } button && Input.GetGamepadButton(button));

    protected static bool KeyDown(string name) => (Enum.TryParse<Key>(name, out var key) && Input.GetKeyDown(key)) || (Pad(name) is { } button && Input.GetGamepadButtonDown(button));

    // A game made for a keyboard is played with a gamepad, and with the buttons of TouchControls on a phone.
    private static GamepadButton? Pad(string key) => key switch { "Space" => GamepadButton.A, "Enter" => GamepadButton.Start, _ => null };

    /// <summary>-1 to 1: arrows, WASD, or the left stick.</summary>
    protected static float Steer(string axis) => Input.GetAxis(axis);

    protected static Vector2 Mouse => SceneManager.ActiveScene.MainCamera is { } camera ? camera.ScreenToWorld(Input.MousePosition) : Vector2.Zero;

    protected static bool Pressed => Input.GetMouseButtonDown(MouseButton.Left);

    protected bool Clicked()
    {
        var off = Vector2.Abs(Mouse - (Vector2)Transform.Position);
        var size = GetComponent<SpriteRenderer>()?.Size ?? Vector2.One;
        var scale = Vector2.Abs((Vector2)Transform.LossyScale);
        return Pressed && off.X <= size.X * scale.X * 0.5f && off.Y <= size.Y * scale.Y * 0.5f;
    }

    // ---- sound, screen, scenes

    protected void Sound(string clip, float volume)
    {
        if (Guid.TryParse(clip, out var id))
        {
            (GetComponent<AudioSource>() ?? GameObject.AddComponent<AudioSource>()).PlayOneShot(new AssetRef(id), Math.Clamp(volume / 100f, 0f, 1f));
        }
    }

    /// <summary>Words on the screen at one of nine places ("top left"); each place has one text.</summary>
    protected void Write(string place, string text, float size)
    {
        if (s_screen is null || s_screen.IsDisposed)
        {
            Written.Clear();
            s_screen = UI.CreateContext().UseDesign();
        }

        if (!Written.TryGetValue(place, out var label))
        {
            var (x, y) = (place.Contains("left") ? 0f : place.Contains("right") ? 1f : 0.5f, place.Contains("top") ? 0f : place.Contains("bottom") ? 1f : 0.5f);
            Written[place] = label = V.Text("").Anchor(new Vector2(x, y), new Vector2(x, y), left: (0.5f - x) * 40f, top: (0.5f - y) * 32f).HitTest(false);
            s_screen.Root.AddChild(label);
        }

        (label.Text, label.Visible) = (text, text.Length > 0);
        label.FontSize(size);
    }

    protected void Scene(string scene)
    {
        if (Guid.TryParse(scene, out var id))
        {
            SceneManager.LoadScene(new AssetRef(id));
        }
    }

    protected static float Timer
    {
        get => Time.TimeSinceStart - s_timer;
        set => s_timer = Time.TimeSinceStart - value;
    }

    // ---- numbers and texts of the whole game, kept from scene to scene

    protected static float Get(string name) => Numbers.GetValueOrDefault(name);

    protected static void Set(string name, float value) => Numbers[name] = value;

    protected static string GetText(string name) => Texts.GetValueOrDefault(name, "");

    protected static void SetText(string name, string value) => Texts[name] = value;

    protected static void Keep(string name) => Save.Set("blocks." + name, Get(name));

    protected static void Recall(string name) => Set(name, Save.Get("blocks." + name, Get(name)));

    protected static string Str(float value) => value == MathF.Floor(value) ? ((long)value).ToString() : MathF.Round(value, 2).ToString(System.Globalization.CultureInfo.InvariantCulture);

    protected static string Str(bool value) => value ? "true" : "false";

    protected static string Str(GameObject? value) => value?.Name ?? "";

    protected static float Any(float from, float to) => from == MathF.Floor(from) && to == MathF.Floor(to) ? Random.Shared.Next((int)MathF.Min(from, to), (int)MathF.Max(from, to) + 1) : from + (Random.Shared.NextSingle() * (to - from));

    protected static float Rest(float a, float b) => b == 0f ? 0f : a - (b * MathF.Floor(a / b));

    protected static float Over(float a, float b) => b == 0f ? 0f : a / b;

    protected static T Item<T>(List<T> list, float number, T none) => number >= 1f && number <= list.Count ? list[(int)number - 1] : none;

    protected static void Put<T>(List<T> list, float number, T value)
    {
        if (number >= 1f && number <= list.Count)
        {
            list[(int)number - 1] = value;
        }
    }

    protected static void Drop<T>(List<T> list, float number)
    {
        if (number >= 1f && number <= list.Count)
        {
            list.RemoveAt((int)number - 1);
        }
    }
}
