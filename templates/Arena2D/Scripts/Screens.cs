using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>
/// Everything written on the screen: hearts, points and waves, the title, the pause and the end. V.Column and V.Row stack
/// things, V.Text writes; docs/ui/components.md of the engine lists the rest.
/// </summary>
public sealed class Screens : Component
{
    public string Title = "{{Name}}";
    public string Story = "Five waves. The last one is big.";

    private readonly List<Icon> _hearts = [];
    private Label _points = null!, _combo = null!, _wave = null!, _heading = null!, _text = null!, _hint = null!;
    private UIElement _top = null!, _cover = null!;
    private Button _button = null!;
    private ProgressBar _boss = null!;
    private GameState? _shown;

    public override void Start()
    {
        var ui = UI.CreateContext().UseDesign();

        _points = V.Title("");
        _combo = V.Strong("").Foreground(new Color(1f, 0.8f, 0.35f));
        _wave = V.Muted("");
        _boss = new ProgressBar { Width = 420, Height = 12, Visible = false };
        var hearts = V.Row().Gap(4);
        for (var i = 0; i < 8; i++)
        {
            var heart = V.Icon(Icons.Heart).FontSize(26).Foreground(new Color(1f, 0.36f, 0.42f));
            _hearts.Add(heart);
            hearts.Child(heart);
        }

        _top = V.Row(hearts, V.Spacer(), V.Column(_wave, _boss).Gap(6).AlignItems(Align.Center), V.Spacer(), _combo, V.Space(18), _points).FillWidth().Padding(20, 14).HitTest(false);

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
        var waves = GetComponent<Waves>()!;
        _points.Text = $"{game.Score}";
        _combo.Text = game.Combo > 1 ? $"x{game.Combo}" : "";
        _wave.Text = waves.Wave == 0 ? "Get ready" : $"Wave {waves.Wave} of {Waves.Plan.Length}";
        var boss = GameObject.Scene.FindObjectsOfType<Boss>().FirstOrDefault();
        _boss.Visible = boss is not null;
        _boss.Value = boss?.Left ?? 0f;
        for (var i = 0; i < _hearts.Count; i++)
        {
            _hearts[i].Visible = i < game.Hearts;
        }

        if (_shown != game.State)
        {
            _shown = game.State;
            Show(game.State);
        }
    }

    private void Show(GameState state)
    {
        var game = Game.Current;
        GetComponent<TouchControls>()!.Enabled = state == GameState.Playing; // the stick and buttons of a phone
        _cover.Visible = state != GameState.Playing;
        _cover.Context?.TakesGamepad = _cover.Visible; // arrows and a gamepad go over its buttons
        _top.Visible = state != GameState.Title;
        (_heading.Text, _text.Text, _button.Text, _hint.Text) = state switch
        {
            GameState.Title => (Title, Game.Best > 0 ? $"{Story} Best so far: {Game.Best}." : Story, "Play", (Application.TouchScreen ? "Left stick runs, right stick shoots, the button dashes." : "W A S D to move, the mouse to shoot, Shift to dash. Or hold Space: it aims by itself. A gamepad works too.")),
            GameState.Paused => ("Pause", "Take your time.", "Go on", "Escape or Start"),
            GameState.Won => ("All of them!", $"{game.Score} points. Best: {Game.Best}", "Play again", Application.TouchScreen ? "" : "Enter or A"),
            GameState.Lost => ("Out of hearts", $"{game.Score} points. Best: {Game.Best}", "Try again", Application.TouchScreen ? "" : "Enter or A"),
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
