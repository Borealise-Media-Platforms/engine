using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>
/// Everything written on the screen: crystals and the clock, the title, the pause and the end. V.Column and V.Row stack
/// things, V.Text writes; docs/ui/components.md of the engine lists the rest.
/// </summary>
public sealed class Screens : Component
{
    public string Title = "{{Name}}";
    public string Story = "Roll to the light at the end. Mind the edges.";

    private readonly List<Icon> _stars = [];
    private Label _points = null!, _clock = null!, _heading = null!, _text = null!, _hint = null!;
    private UIElement _top = null!, _cover = null!, _starRow = null!;
    private Button _button = null!;
    private GameState? _shown;

    public override void Start()
    {
        var ui = UI.CreateContext().UseDesign();

        _points = V.Title("");
        _clock = V.Title("");
        var stars = V.Row().Gap(8);
        for (var i = 0; i < 3; i++)
        {
            var star = V.Icon(Icons.Star).FontSize(44);
            _stars.Add(star);
            stars.Child(star);
        }

        _top = V.Row(V.Icon(Icons.Gem).FontSize(24).Foreground(new Color(0.45f, 0.95f, 1f)), V.Space(8), _points, V.Spacer(), _clock).FillWidth().Padding(20, 14).HitTest(false);

        _heading = V.Display("").FontSize(58);
        _text = V.Text("").FontSize(20);
        _hint = V.Muted("");
        _button = V.Button("Play", onClick: Press);
        _cover = V.Column(_heading, _starRow = stars, _text, V.Space(8), _button.Width(220), _hint).Gap(14).AlignItems(Align.Center).Justify(Justify.Center).Fill().Background(new Color(0.05f, 0.04f, 0.12f, 0.72f));

        ui.Mount(() => V.Stack(_top, _cover).Fill().HitTest(false));
    }

    public override void Update()
    {
        var game = Game.Current;
        _points.Text = $"{game.Crystals} / {game.AllCrystals}";
        _clock.Text = $"{(int)game.Seconds / 60}:{(int)game.Seconds % 60:00}";
        if (_shown != game.State)
        {
            _shown = game.State;
            Show(game.State);
        }
    }

    private void Show(GameState state)
    {
        var game = Game.Current;
        _cover.Visible = state != GameState.Playing;
        _cover.Context?.TakesGamepad = _cover.Visible; // arrows and a gamepad go over its buttons
        _top.Visible = state != GameState.Title;
        _starRow.Visible = state == GameState.Won;
        for (var i = 0; i < _stars.Count; i++)
        {
            _stars[i].Foreground(i < game.Stars ? new Color(1f, 0.82f, 0.25f) : new Color(1f, 1f, 1f, 0.18f));
        }

        (_heading.Text, _text.Text, _button.Text, _hint.Text) = state switch
        {
            GameState.Title => (Title, Story, "Play", "W A S D to roll, Space to hop, Q and E turn the view, R starts over. A gamepad works too."),
            GameState.Paused => ("Pause", "Take your time.", "Go on", "Escape or Start"),
            GameState.Won => ("You made it!", $"{game.Score} points: {game.Crystals} of {game.AllCrystals} crystals, {game.Seconds:0.0} seconds, {game.Falls} falls. Best: {Game.Best}", "Play again", "Enter or A"),
            _ => ("", "", "", ""),
        };
    }

    private static void Press()
    {
        if (Game.Current.State is GameState.Title or GameState.Paused)
        {
            Game.Current.Play();
        }
        else
        {
            Game.Current.NewGame();
        }
    }
}
