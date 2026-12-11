# Screens and navigation

A menu with many pages does not keep an enum and a hand-written list of builders. Each page is a class, found by
reflection the way input processors are (`docs/engine/input.md`).

```csharp
public abstract class MenuScreen : UIScreen;            // one base per navigation

[UIScreen("rooms", Title = "Rooms", Group = "Play", Order = 10, Icon = Icons.Earth)]
public sealed class RoomsScreen(RoomsService rooms) : MenuScreen
{
    protected override UIElement Build() => V.Column(/* ... */);
    protected override void OnEnter() => rooms.Refresh();  // each time it shows
}

var registry = new UIScreenRegistry<MenuScreen>().Discover([typeof(MenuScreen).Assembly], services);
var nav = new UINavigator<MenuScreen>(registry);
nav.Open("rooms");
```

- **Discovery** (`UIScreenRegistry<T>`) looks only in the assemblies given and caches what it found per assembly. It
  orders screens by `Order`, then by id. Each screen is built with the public constructor that takes the most
  parameters the service provider can supply, then initialized. A screen that cannot be built or initialized, an
  abstract one, or a duplicate id is left out and listed in `Problems`; none of these is fatal. Trimmed builds use
  `Register` instead.
- **Metadata** on `[UIScreen]` (title, group, order, icon, key hint, hidden) is enough for a navigation to build its
  list from `registry.Screens`.
- **Lifecycle** (`UIScreenState`): Created, Ready (initialized once), Active (`OnEnter`) and Inactive (`OnExit`), then
  Disposed with the registry. `View` is built on first use and kept, so hiding a screen keeps its state; `Rebuild` drops it so the next show builds it again (the language changed). A transition
  the state does not allow throws.
- **Navigator** (`UINavigator<T>`):
  - `Open`: makes the given page the only screen and calls its `OnChosen` (a fresh start), even when it is already showing.
  - `Push`: adds a nested page; pushing a screen already in the stack returns to it.
  - `Replace`: swaps the top screen.
  - `Back`: first asks the screen (`OnBack`, for steps inside it), then pops. It returns false at the root.
  - `Close`.

  Exactly one screen is active while the stack is not empty. `Current` is a signal, so `V.Pages`-style views and
  effects follow it.
