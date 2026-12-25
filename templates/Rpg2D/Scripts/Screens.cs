using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>
/// Everything written on the screen: hearts and what you carry, conversations with their answers, the title, the pause and the
/// end. V.Column and V.Row stack things, V.Text writes.
/// </summary>
public sealed class Screens : Component
{
    private const int MostAnswers = 4;

    public string Title = "{{Name}}";
    public string Words = "The lantern of Mossfield has gone out.";
    public string WonWords = "The lantern burns again, and Mossfield sleeps without fear.";

    /// <summary>What is shown of the things you carry, by their names in the conversations.</summary>
    public string[] Carried = ["sword", "mushroom", "key", "ember"];

    /// <summary>Letters a second.</summary>
    public float TalkSpeed = 45f;

    private readonly List<Icon> _hearts = [];
    private readonly List<Button> _answers = [];
    private Label _bag = null!, _near = null!, _speaker = null!, _says = null!, _heading = null!, _text = null!, _hint = null!;
    private UIElement _top = null!, _box = null!, _cover = null!;
    private Button _next = null!, _first = null!, _second = null!;
    private GameState? _shown;
    private string _line = "";
    private float _letters;
    private int _chosen;

    public override void Start()
    {
        var ui = UI.CreateContext().UseDesign();

        var hearts = V.Row().Gap(4);
        for (var i = 0; i < 8; i++)
        {
            var heart = V.Icon(Icons.Heart).FontSize(24).Foreground(new Color(1f, 0.36f, 0.42f));
            _hearts.Add(heart);
            hearts.Child(heart);
        }

        _bag = V.Text("");
        _top = V.Row(hearts, V.Spacer(), _bag).FillWidth().Padding(20, 14).HitTest(false);
        _near = V.Text("").FontSize(16);

        _speaker = V.Title("");
        _says = V.Text("").FontSize(20).Wrap();
        var answers = V.Column().Gap(6);
        for (var i = 0; i < MostAnswers; i++)
        {
            var index = i;
            var answer = V.Button("", ButtonVariant.Secondary, onClick: () => Answer(index)).Focusable(false);
            _answers.Add(answer);
            answers.Child(answer);
        }

        _next = V.Button("Go on", ButtonVariant.Quiet, onClick: GoOn).Focusable(false);
        _box = V.Column(V.Spacer(), V.Card(_speaker, _says, answers, V.Row(V.Spacer(), _next).FillWidth()).Gap(10).FillWidth().MaxWidth(820).OnClick(Tapped)).AlignItems(Align.Center).Padding(20).Fill();

        _heading = V.Display("").FontSize(58);
        _text = V.Text("").FontSize(20);
        _hint = V.Muted("");
        _first = V.Button("", onClick: () => Press(first: true));
        _second = V.Button("New game", ButtonVariant.Secondary, onClick: () => Press(first: false));
        _cover = V.Column(_heading, _text, V.Space(8), _first.Width(240), _second.Width(240), _hint).Gap(12).AlignItems(Align.Center).Justify(Justify.Center).Fill().Background(new Color(0.03f, 0.04f, 0.1f, 0.78f));

        ui.Mount(() => V.Stack(_top, V.Column(V.Spacer(), _near).AlignItems(Align.Center).Padding(20).Fill().HitTest(false), _box, _cover).Fill().HitTest(false));
    }

    public override void Update()
    {
        var game = Game.Current;
        for (var i = 0; i < _hearts.Count; i++)
        {
            _hearts[i].Visible = i < Story.Hearts;
        }

        _bag.Text = string.Join("     ", Carried.Where(c => Story.Get(c) > 0).Select(c => Story.Get(c) > 1 ? $"{c} x{Story.Get(c)}" : c));
        _near.Text = game.IsPlaying && GameObject.Scene.FindActive<Hero>()?.Near is { } near ? (Application.TouchScreen ? near.GameObject.Name : $"{near.GameObject.Name}  [Space]") : "";
        var changed = _shown != game.State;
        if (changed)
        {
            _shown = game.State;
            Show(game.State);
        }

        if (game.State == GameState.Talking)
        {
            ShowTalk(game.Talk!, justBegun: changed);
        }
        else if (game.State != GameState.Playing && !changed && Controls.Act)
        {
            Press(first: true);
        }
    }

    private void ShowTalk(Dialog talk, bool justBegun)
    {
        if (justBegun || !ReferenceEquals(_line, talk.Text))
        {
            (_line, _letters, _chosen) = (talk.Text, 0f, 0);
        }

        _letters += Time.UnscaledDeltaTime * TalkSpeed;
        var all = _letters >= talk.Text.Length;
        (_speaker.Text, _says.Text) = (talk.Speaker, all ? talk.Text : talk.Text[..(int)_letters]);
        if (all && talk.Answers.Count > 0)
        {
            _chosen = Math.Clamp(_chosen + (Controls.Down ? 1 : 0) - (Controls.Up ? 1 : 0), 0, talk.Answers.Count - 1);
        }

        for (var i = 0; i < _answers.Count; i++)
        {
            _answers[i].Visible = all && i < talk.Answers.Count;
            if (_answers[i].Visible)
            {
                _answers[i].Text = i == _chosen ? $"> {talk.Answers[i].Text}" : talk.Answers[i].Text;
            }
        }

        _next.Visible = talk.Answers.Count == 0 || !all;
        if (Controls.Act && !justBegun)
        {
            GoOn();
        }
    }

    /// <summary>A tap anywhere on the box goes on, but does not choose an answer.</summary>
    private void Tapped()
    {
        if (_next.Visible)
        {
            GoOn();
        }
    }

    /// <summary>First the whole line at once, then the next one or the chosen answer.</summary>
    private void GoOn()
    {
        if (Game.Current.Talk is not { } talk)
        {
            return;
        }

        if (_letters < talk.Text.Length)
        {
            _letters = talk.Text.Length;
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
        if (Game.Current.Talk is { } talk && index < talk.Answers.Count)
        {
            talk.Answer(index);
            After(talk);
        }
    }

    private void After(Dialog talk)
    {
        _line = "";
        if (talk.Over)
        {
            Game.Current.EndTalk();
        }
    }

    private void Show(GameState state)
    {
        GetComponent<TouchControls>()!.Enabled = state == GameState.Playing; // the stick and button of a phone
        _cover.Visible = state is not (GameState.Playing or GameState.Talking);
        _top.Visible = state != GameState.Title;
        _box.Visible = state == GameState.Talking;
        _second.Visible = state == GameState.Title && Story.HasSave;
        (_heading.Text, _text.Text, _first.Text, _hint.Text) = state switch
        {
            GameState.Title => (Title, Words, Story.HasSave ? "Continue" : "Play", Application.TouchScreen ? "The stick walks, the button talks and fights." : "W A S D or arrows to walk, Space to talk and to fight. A gamepad works too."),
            GameState.Paused => ("Pause", "Your way so far is kept.", "Go on", ""),
            GameState.Won => ("The end", WonWords, "Play again", ""),
            GameState.Lost => ("The shadows got you", "You wake up where you last talked to somebody.", "Try again", ""),
            _ => ("", "", "", ""),
        };
    }

    private void Press(bool first)
    {
        var game = Game.Current;
        if (game.State == GameState.Paused)
        {
            game.Resume();
        }
        else if (first && Story.HasSave && game.State != GameState.Won)
        {
            game.Continue();
        }
        else
        {
            game.NewGame();
        }
    }
}
