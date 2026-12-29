// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

/// <summary>
/// The box on the screen in which a <see cref="Conversation"/> is held: who speaks, the text letter by letter, and the answers. Space, E, Enter, a
/// gamepad's A or a tap goes on; arrows and W S choose. Without one in the scene, <see cref="Show(Conversation)"/> makes one.
/// <code>await ConversationBox.Show(new Conversation(text));   // the code goes on once they are done talking</code>
/// </summary>
[ComponentId("Borealise.Engine.ConversationBox")]
public sealed class ConversationBox : Component
{
    private readonly List<Button> _answers = [];
    private UIContext? _context;
    private Label _speaker = null!, _says = null!;
    private UIElement _choices = null!;
    private Button _next = null!;
    private Conversation? _talk;
    private TaskCompletionSource? _over;
    private float _letters;
    private Scene? _held; // the scene whose time it holds
    private int _chosen;
    private long _since;

    /// <summary>Letters a second; 0 shows a text at once.</summary>
    [SerializeField]
    public float LettersPerSecond { get; set; } = 45f;

    /// <summary>Everything that moves by <c>Time.DeltaTime</c> stands still while somebody talks.</summary>
    [SerializeField]
    public bool PausesGame { get; set; } = true;

    /// <summary>What the button below the text says.</summary>
    [SerializeField]
    public string GoOnText { get; set; } = "Go on";

    [SerializeField]
    public float MaxWidth { get; set; } = 820f;

    /// <summary>Whether somebody is talking in the current scene, or was until this frame: the press that ends a conversation must do nothing else.</summary>
    public static bool IsOpen => SceneManager.ActiveScene.FindActive<ConversationBox>() is { } box && (box._talk is not null || Time.FrameCount <= box._since);

    /// <summary>Holds the conversation in the scene's box. The task ends with it; one that is under way ends first.</summary>
    public static Task Show(Conversation talk)
    {
        ArgumentNullException.ThrowIfNull(talk);
        var scene = SceneManager.ActiveScene;
        return (scene.FindActive<ConversationBox>() ?? scene.CreateGameObject("Conversation Box").AddComponent<ConversationBox>()).Begin(talk);
    }

    public override void Update()
    {
        if (_talk is not { } talk)
        {
            return;
        }

        Input.NeedPointer(); // answers can be clicked
        var all = LettersPerSecond <= 0f || (_letters += Time.UnscaledDeltaTime * LettersPerSecond) >= Letters(talk);
        if (all && talk.Answers.Count > 0)
        {
            var step = (Pressed(Key.S, Key.Down, GamepadButton.DpadDown) ? 1 : 0) - (Pressed(Key.W, Key.Up, GamepadButton.DpadUp) ? 1 : 0);
            _chosen = Math.Clamp(_chosen + step, 0, talk.Answers.Count - 1);
        }

        Write(talk, all);
        if (Time.FrameCount > _since && (Pressed(Key.Space, Key.E, GamepadButton.A) || Input.GetKeyDown(Key.Enter)))
        {
            GoOn();
        }
    }

    public override void OnDisable()
    {
        End();
        _context?.Dispose();
        _context = null;
    }

    private Task Begin(Conversation talk)
    {
        End();
        if (talk.Over)
        {
            return Task.CompletedTask; // it only did something and said nothing
        }

        (_talk, _letters, _chosen, _since) = (talk, 0f, 0, Time.FrameCount);
        _over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (PausesGame)
        {
            _held = GameObject.Scene;
            _held.HoldTime(this);
        }

        Build();
        _context!.Visible = true;
        Write(talk, all: false);
        return _over.Task;
    }

    private void End()
    {
        if (_talk is null)
        {
            return;
        }

        (_talk, _since) = (null, Time.FrameCount);
        _context?.Visible = false;
        _held?.ReleaseTime(this);
        _held = null;

        _over?.TrySetResult();
    }

    private void Build()
    {
        if (_context is { IsDisposed: false })
        {
            return;
        }

        _context = UISystem.For(GameObject.Scene)?.CreateContext().UseDesign() ?? throw new InvalidOperationException("The scene has no UI to talk in.");
        _speaker = V.Title("");
        _says = V.Text("").FontSize(20).Wrap();
        _says.Markup = true;
        _speaker.Translated = _says.Translated = false; // the conversation is translated already
        _choices = V.Column().Gap(6);
        _answers.Clear();
        _next = V.Button(GoOnText, ButtonVariant.Quiet, onClick: GoOn).Focusable(false);
        var card = V.Card(_speaker, _says, _choices, V.Row(V.Spacer(), _next).FillWidth()).Gap(10).FillWidth().MaxWidth(MaxWidth).OnClick(Tapped);
        _context.Root.AddChild(V.Column(V.Spacer(), card).AlignItems(Align.Center).Padding(20).Fill().HitTest(false));
    }

    private void Write(Conversation talk, bool all)
    {
        // The label has all of the text from the start, so that no word jumps to the next line while it is being said.
        (_speaker.Text, _says.Text, _says.Letters) = (talk.Speaker, talk.Text, all ? int.MaxValue : (int)_letters);
        while (_answers.Count < talk.Answers.Count)
        {
            var index = _answers.Count;
            var answer = V.Button("", ButtonVariant.Secondary, onClick: () => Answer(index)).Focusable(false);
            answer.Translated = false;
            _answers.Add(answer);
            _choices.AddChild(answer);
        }

        for (var i = 0; i < _answers.Count; i++)
        {
            _answers[i].Visible = all && i < talk.Answers.Count;
            if (_answers[i].Visible)
            {
                _answers[i].Text = i == _chosen ? $"> {talk.Answers[i].Text}" : talk.Answers[i].Text;
            }
        }

        _choices.Visible = all && talk.Answers.Count > 0;
        _next.Visible = !_choices.Visible;
    }

    /// <summary>How many letters there are to say: the marks in the text are none.</summary>
    private int Letters(Conversation talk)
    {
        _says.Text = talk.Text;
        return _says.LetterCount;
    }

    private static bool Pressed(Key one, Key other, GamepadButton button) => Input.GetKeyDown(one) || Input.GetKeyDown(other) || Input.GetGamepadButtonDown(button);

    /// <summary>A tap anywhere on the box goes on, but does not choose an answer.</summary>
    private void Tapped()
    {
        if (_next.Visible)
        {
            GoOn();
        }
    }

    /// <summary>First the whole text at once, then the next one or the chosen answer.</summary>
    private void GoOn()
    {
        if (_talk is not { } talk)
        {
            return;
        }

        if (LettersPerSecond > 0f && _letters < Letters(talk))
        {
            _letters = Letters(talk);
        }
        else if (talk.Answers.Count > 0)
        {
            Answer(_chosen);
        }
        else
        {
            talk.Next();
            After(talk);
        }
    }

    private void Answer(int index)
    {
        if (_talk is { } talk && index < talk.Answers.Count)
        {
            talk.Answer(index);
            After(talk);
        }
    }

    private void After(Conversation talk)
    {
        (_letters, _chosen) = (0f, 0);
        if (talk.Over)
        {
            End();
        }
    }
}

/// <summary>
/// Somebody or something with a conversation: a person, a sign, a chest. When <see cref="Who"/> comes near and presses Space, E, Enter or a
/// gamepad's A, it begins in the <see cref="ConversationBox"/>. Of several near ones the nearest talks. In code: <see cref="Begin"/>.
/// </summary>
[ComponentId("Borealise.Engine.Talk")]
public sealed class Talk : Component
{
    /// <summary>A text file, written as <see cref="Conversation"/> says.</summary>
    [SerializeField]
    [AssetType(AssetTypes.Text)]
    public AssetRef Conversation { get; set; }

    /// <summary>The part of the file to begin with. Empty: at the top.</summary>
    [SerializeField]
    public string Part { get; set; } = "";

    /// <summary>What {tag} is in the file.</summary>
    [SerializeField]
    public string Tag { get; set; } = "";

    /// <summary>The player. Nobody: only code begins the conversation.</summary>
    [SerializeField]
    public GameObject? Who { get; set; }

    /// <summary>How near they have to come.</summary>
    [SerializeField]
    public float Reach { get; set; } = 1.5f;

    /// <summary>Begins by itself as soon as the scene does.</summary>
    [SerializeField]
    public bool AtStart { get; set; }

    /// <summary>Whether <see cref="Who"/> is near enough, and nobody else is nearer: show a hint then.</summary>
    public bool IsNear => Distance is { } mine && mine <= Reach && !GameObject.Scene.FindObjectsOfType<Talk>().Any(o => o != this && o.IsActiveAndEnabled && o.Who == Who && o.Distance is { } theirs && theirs <= o.Reach && theirs < mine);

    private float? Distance => Who is { IsDestroyed: false } who ? Vector3.Distance(who.Transform.Position, Transform.Position) : null;

    public override void Start()
    {
        if (AtStart)
        {
            _ = Begin();
        }
    }

    public override void Update()
    {
        if (Who is not null && (Input.GetKeyDown(Key.Space) || Input.GetKeyDown(Key.E) || Input.GetKeyDown(Key.Enter) || Input.GetGamepadButtonDown(GamepadButton.A)) && !ConversationBox.IsOpen && IsNear)
        {
            _ = Begin();
        }
    }

    /// <summary>Begins the conversation. The task ends with it.</summary>
    public Task Begin()
    {
        if (Conversation.IsNone)
        {
            Log.Warn($"{GameObject.Name} has no conversation. Choose a text file.");
            return Task.CompletedTask;
        }

        var reader = GameObject.Scene.TextAssets ?? throw new InvalidOperationException("There are no assets to read the conversation from.");
        return ConversationBox.Show(new Conversation(reader.ReadText(Conversation, AssetTypes.Text), GameObject.Name, Part, Tag));
    }
}
