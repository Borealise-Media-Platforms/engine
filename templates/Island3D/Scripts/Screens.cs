using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>Everything written on the screen: hearts and lanterns, the title, the pause and the end.</summary>
public sealed class Screens : Component
{
    public string Title = "{{Name}}";
    public string Story = "Light every lantern.";

    private readonly List<Icon> _hearts = [];
    private Label _lanterns = null!, _heading = null!, _text = null!, _hint = null!;
    private UIElement _top = null!, _cover = null!;
    private Button _button = null!;
    private GameState? _shown;

    public override void Start()
    {
        var ui = UI.CreateContext().UseDesign();
        var hearts = V.Row().Gap(4);
        for (var i = 0; i < 6; i++)
        {
            var heart = V.Icon(Icons.Heart).FontSize(26).Foreground(new Color(1f, 0.36f, 0.42f));
            _hearts.Add(heart);
            hearts.Child(heart);
        }

        _lanterns = V.Title("");
        _top = V.Row(hearts, V.Spacer(), _lanterns).FillWidth().Padding(20, 14).HitTest(false);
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
        _lanterns.Text = game.AllLit ? "To the gate!" : $"{game.Lit} / {game.Lanterns}";
        for (var i = 0; i < _hearts.Count; i++)
        {
            _hearts[i].Visible = i < game.Hearts;
        }

        if (_shown == game.State)
        {
            return;
        }

        _shown = game.State;
        _cover.Visible = game.State != GameState.Playing;
        _cover.Context?.TakesGamepad = _cover.Visible; // arrows and a gamepad go over its buttons
        _top.Visible = game.State != GameState.Title;
        (_heading.Text, _text.Text, _button.Text, _hint.Text) = game.State switch
        {
            GameState.Title => (Title, Story, "Play", "W A S D to walk, Shift to run, Space to jump, the mouse looks around. A gamepad works too."),
            GameState.Paused => ("Pause", "Nobody sees you now.", "Go on", "Escape or Start"),
            GameState.Won => ("The island shines", $"All {game.Lanterns} lanterns in {game.Seconds:0} seconds, with {game.Hearts} hearts left.", "Play again", "Enter or A"),
            GameState.Lost => ("Caught", $"{game.Lit} of {game.Lanterns} lanterns.", "Once more", "Enter or A"),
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
