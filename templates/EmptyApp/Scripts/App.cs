using Borealise.Engine;
using Borealise.Engine.Reactivity;
using Borealise.Engine.UI;

namespace {{Identifier}};

/// <summary>The whole app. A Signal is a value that the interface follows: set it, and what shows it changes by itself.</summary>
public sealed class App : Component
{
    private readonly Signal<int> _count = Signal.Create(0);

    public override void Start() => UI.CreateContext().UseDesign().Mount(() =>
        V.Column(
            V.Display("{{Name}}"),
            V.Text(() => _count.Value == 0 ? "Press the button." : $"Pressed {_count.Value} times.").Class("muted"),
            V.Button("Press me", onClick: () => _count.Value++, icon: Icons.Plus))
        .Gap(16).AlignItems(Align.Center).Justify(Justify.Center).Fill().Background(t => t.Void));
}
