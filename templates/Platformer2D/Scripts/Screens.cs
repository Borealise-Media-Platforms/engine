using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>
/// Everything written on the screen: hearts and points, the title, the pause and the end. V.Column and V.Row stack
/// things, V.Text writes; docs/ui/components.md of the engine lists the rest.
/// </summary>
public sealed class Screens : Component
{
    public string Title = "{{Name}}";
    public string Story = "Get to the flag. Coins on the way are yours.";
    public string LevelName = "Level 1";

    private readonly List<Icon> _hearts = [];
    private Label _points = null!, _clock = null!, _heading = null!, _text = null!, _hint = null!;
    private UIElement _top = null!, _cover = null!;
    private Button _button = null!;
    private GameState? _shown;

    public override void Start()
    {
        var ui = UI.CreateContext().UseDesign();

        _points = V.Title("");
        _clock = V.Muted("");
        var hearts = V.Row().Gap(4);
        for (var i = 0; i < 6; i++)
        {
            var heart = V.Icon(Icons.Heart).FontSize(26).Foreground(new Color(1f, 0.36f, 0.42f));
            _hearts.Add(heart);
            hearts.Child(heart);
        }

        _top = V.Row(hearts, V.Spacer(), V.Muted(LevelName), V.Spacer(), _clock, V.Space(18), _points).FillWidth().Padding(20, 14).HitTest(false);

        _heading = V.Display("").FontSize(58);
        _text = V.Text("").FontSize(20);
        _hint = V.Muted("");
        _button = V.Button("Play", onClick: Press);
        _cover = V.Column(_heading, _text, V.Space(8), _button.Width(220), _hint).Gap(14).AlignItems(Align.Center).Justify(Justify.Center).Fill().Background(new Color(0.05f, 0.04f, 0.12f, 0.72f));

        ui.Mount(() => V.Stack(_top, _cover).Fill().HitTest(false));
    }

    public override void Update()
    {
        var game = Game.Current;
        _points.Text = $"{Game.Score}";
        _clock.Text = $"{(int)Game.Seconds / 60}:{(int)Game.Seconds % 60:00}";
        for (var i = 0; i < _hearts.Count; i++)
        {
            _hearts[i].Visible = i < Game.Hearts;
        }

        if (_shown != game.State)
        {
            _shown = game.State;
            Show(game.State);
        }
    }

    private void Show(GameState state)
    {
        GetComponent<TouchControls>()!.Enabled = state == GameState.Playing; // the stick and buttons of a phone
        _cover.Visible = state != GameState.Playing;
        _cover.Context?.TakesGamepad = _cover.Visible; // arrows and a gamepad go over its buttons
        _top.Visible = state != GameState.Title;
        _button.Visible = state != GameState.LevelDone;
        (_heading.Text, _text.Text, _button.Text, _hint.Text) = state switch
        {
            GameState.Title => (Title, Game.Best > 0 ? $"{Story} Best so far: {Game.Best}." : Story, "Play", Application.TouchScreen ? "The stick runs, the button jumps." : "A D or arrows to run, Space to jump. A gamepad works too."),
            GameState.Paused => ("Pause", "Take your time.", "Go on", "Escape or Start"),
            GameState.LevelDone => ("Done!", $"{Game.Score} points so far", "", ""),
            GameState.Won => ("You made it!", $"{Game.Score} points in {Game.Seconds:0} seconds. Best: {Game.Best}", "Play again", Application.TouchScreen ? "" : "Enter or A"),
            GameState.Lost => ("Out of hearts", $"{Game.Score} points. Best: {Game.Best}", "Try again", Application.TouchScreen ? "" : "Enter or A"),
            _ => ("", "", "", ""),
        };
    }

    private static void Press()
    {
        if (Game.Current.State == GameState.Paused)
        {
            Game.Current.Resume();
        }
        else
        {
            Game.Current.NewGame();
        }
    }
}
