using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>
/// Everything written on the screen: hearts and what you carry, the title, the pause and the end. Conversations have the engine's
/// Conversation Box. What is written here is translated by itself, from Assets/Texts.csv. V.Column and V.Row stack things, V.Text writes.
/// </summary>
public sealed class Screens : Component
{
    public string Title = "{{Name}}";
    public string Words = "The lantern of Mossfield has gone out.";
    public string WonWords = "The lantern burns again, and Mossfield sleeps without fear.";

    /// <summary>What is shown of the things you carry, by their names in the conversations.</summary>
    public string[] Carried = ["sword", "mushroom", "key", "ember"];

    private readonly List<Icon> _hearts = [];
    private Label _bag = null!, _near = null!, _heading = null!, _text = null!, _hint = null!;
    private UIElement _top = null!, _cover = null!;
    private Button _first = null!, _second = null!, _language = null!;
    private GameState? _shown;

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

        _heading = V.Display("").FontSize(58);
        _text = V.Text("").FontSize(20);
        _hint = V.Muted("");
        _first = V.Button("", onClick: () => Press(first: true));
        _second = V.Button("New game", ButtonVariant.Secondary, onClick: () => Press(first: false));
        _language = V.Button("", ButtonVariant.Quiet, onClick: NextLanguage);
        _cover = V.Column(_heading, _text, V.Space(8), _first.Width(240), _second.Width(240), _language, _hint).Gap(12).AlignItems(Align.Center).Justify(Justify.Center).Fill().Background(new Color(0.03f, 0.04f, 0.1f, 0.78f));

        ui.Mount(() => V.Stack(_top, V.Column(V.Spacer(), _near).AlignItems(Align.Center).Padding(20).Fill().HitTest(false), _cover).Fill().HitTest(false));
    }

    public override void Update()
    {
        var game = Game.Current;
        for (var i = 0; i < _hearts.Count; i++)
        {
            _hearts[i].Visible = i < Journey.Hearts;
        }

        _bag.Text = string.Join("     ", Carried.Where(c => Story.Get(c) > 0).Select(c => Story.Get(c) > 1 ? $"{Language.Text(c)} x{Story.Get(c)}" : Language.Text(c)));
        _near.Text = game.IsPlaying && GameObject.Scene.FindActive<Hero>()?.Near is { } near ? Language.Text(near.GameObject.Name) + (Application.TouchScreen ? "" : "  [Space]") : "";
        var changed = _shown != game.State;
        if (changed)
        {
            _shown = game.State;
            Show(game.State);
        }

        _language.Text = Language.NameOf(Language.Current);
        if (_cover.Visible && !changed && Controls.Act)
        {
            Press(first: true);
        }
    }

    private void Show(GameState state)
    {
        GetComponent<TouchControls>()!.Enabled = state == GameState.Playing; // the stick and button of a phone
        _cover.Visible = state is not (GameState.Playing or GameState.Talking or GameState.Watching);
        _cover.Context?.TakesGamepad = _cover.Visible; // arrows and a gamepad go over its buttons
        _top.Visible = state is not (GameState.Title or GameState.Watching);
        _language.Visible = state is GameState.Title or GameState.Paused && Language.All.Count > 1;
        _second.Visible = state == GameState.Title && Journey.HasSave;
        (_heading.Text, _text.Text, _first.Text, _hint.Text) = state switch
        {
            GameState.Title => (Title, Words, Journey.HasSave ? "Continue" : "Play", Application.TouchScreen ? "The stick walks, the button talks and fights." : "W A S D or arrows to walk, Space to talk and to fight. A gamepad works too."),
            GameState.Paused => ("Pause", "Your way so far is kept.", "Go on", ""),
            GameState.Won => ("The end", WonWords, "Play again", ""),
            GameState.Lost => ("The shadows got you", "You wake up where you last talked to somebody.", "Try again", ""),
            _ => ("", "", "", ""),
        };
    }

    private static void NextLanguage()
    {
        var all = Language.All.ToList();
        if (all.Count > 1)
        {
            Language.Current = all[(all.IndexOf(Language.Current) + 1) % all.Count];
        }
    }

    private void Press(bool first)
    {
        var game = Game.Current;
        if (game.State == GameState.Paused)
        {
            game.Resume();
        }
        else if (first && Journey.HasSave && game.State != GameState.Won)
        {
            game.Continue();
        }
        else
        {
            game.NewGame();
        }
    }
}
