using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>Everything written on the screen: the time, who has how many coins, how friends get here, and who has won.</summary>
public sealed class Screens : Component
{
    private const int Lines = 8;
    private readonly List<Label> _names = [];
    private Label _time = null!, _room = null!, _winner = null!;

    public override void Start()
    {
        var ui = UI.CreateContext().UseDesign();
        _time = V.Title("");
        _room = V.Muted("");
        _winner = V.Display("").FontSize(52);
        var list = V.Column().Gap(2);
        for (var i = 0; i < Lines; i++)
        {
            _names.Add(V.Strong(""));
            list.Child(_names[i]);
        }

        ui.Mount(() => V.Stack(
            V.Column(V.Row(list, V.Spacer(), _time).FillWidth(), V.Spacer(), _room).Fill().Padding(20, 14).HitTest(false),
            V.Column(_winner).AlignItems(Align.Center).Justify(Justify.Center).Fill().HitTest(false)).Fill().HitTest(false));
    }

    public override void Update()
    {
        var racers = GameObject.Scene.FindObjectsOfType<Racer>().OrderByDescending(r => r.Points).ToList();
        for (var i = 0; i < Lines; i++)
        {
            var owner = i < racers.Count ? racers[i].GetComponent<SharedObject>()!.Owner : null;
            _names[i].Text = owner is null ? "" : $"{racers[i].Points}  {(owner.IsMe ? "You" : owner)}";
            _names[i].Foreground(owner is null ? Color.White : Look.Of(owner));
        }

        var over = Game.Current.State == GameState.Over && Game.Round > 0;
        _time.Text = over ? "" : $"{Game.Left}";
        _winner.Text = !over || racers.Count == 0 ? "" : racers.Count > 1 && racers[0].Points == racers[1].Points ? "A draw" : racers[0].GetComponent<SharedObject>()!.IsMine ? "You win!" : $"{racers[0].GetComponent<SharedObject>()!.Owner} wins";
        _room.Text = GetComponent<RoomPlayers>()!.IsJoining ? "Looking for a room ..."
            : !Room.IsIn ? $"Playing alone. {Room.Problem}"
            : Room.Link.Length > 0 ? $"Friends join at {Room.Link}" : $"Room {Room.Name}";
    }
}
