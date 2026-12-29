// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.InputActions;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.InputMaps;

/// <summary>
/// The Input tab: the project's actions on the left, with what each does while the game plays, and the controls of the chosen one beside
/// them. A click on a control waits for the key, mouse button or gamepad button to put there. Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and
/// redo; a game that plays gets a change at once.
/// </summary>
internal sealed class InputActionsView : ShellPanel
{
    private const float Pushed = 0.6f;
    private static readonly string[] Kinds = ["Button", "Axis (one direction and back)", "Vector (up, left, down, right)", "Delta (movement, such as a mouse look)"];
    private readonly EditorApp _editor;
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _message = new() { Foreground = ShellTheme.Error, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly StackPanel _empty = new() { Margin = new Thickness(12), Spacing = 8 };
    private readonly ListBox _list = new() { Background = Brushes.Transparent, Styles = { ShellTheme.CompactItems() } };
    private readonly StackPanel _settings = new() { Margin = new Thickness(0, 4, 0, 12) };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("240,4,*") };
    private readonly List<PropertyRow> _rows = [];
    private readonly Dictionary<string, (Border Light, TextBlock Value)> _live = new(StringComparer.Ordinal);
    private InputMapDocument? _document;
    private string? _chosen;
    private string? _listed;
    private string? _built;
    private InputActionDefinition? _builtFor;
    private (InputBindingSet Binding, int Place)? _asks;
    private Button? _asking;
    private bool _padRests;
    private bool _listing;

    public InputActionsView(EditorApp editor)
    {
        _editor = editor;
        Focusable = true;
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(4, 3) };
        toolbar.Children.AddRange([
            _file,
            ShellTheme.IconButton(Icons.Save, "Save (Ctrl+S)", () => Save(), 28),
            ShellTheme.IconButton(Icons.Undo2, "Undo (Ctrl+Z)", () => Change(d => d.Undo()), 28),
            ShellTheme.IconButton(Icons.Redo2, "Redo (Ctrl+Y)", () => Change(d => d.Redo()), 28),
            ShellTheme.Separator(),
            ShellTheme.IconButton(Icons.Plus, "New action", NewAction, 28),
            ShellTheme.IconButton(Icons.Trash2, "Delete the chosen action (Del)", Delete, 28),
        ]);
        _empty.Children.AddRange([
            new TextBlock { Text = "The game asks for an action, such as \"jump\", and here you say which keys, buttons and gamepad buttons it is. Players can change them.", Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap },
            Wide("New action", NewAction),
            Wide("Add move, jump, interact, pause", () => Change(d => d.AddUsual())),
        ]);
        _list.SelectionChanged += (_, _) =>
        {
            if (!_listing && _list.SelectedItem is ListBoxItem { Tag: string name })
            {
                _chosen = name;
                Ask(null, rebuild: false);
                Show();
            }
        };
        var left = new Panel { Children = { _list, _empty } };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        var right = new ScrollViewer { Content = _settings, Padding = new Thickness(0, 0, 10, 0) };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(right, 2);
        _body.Children.AddRange([left, splitter, right]);
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        Children.AddRange([toolbar, _message, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        DetachedFromVisualTree += (_, _) => Ask(null);
        editor.ShellDrafts.Add(() => Drafts);
        editor.ShellDiskChecks.Add(() =>
        {
            var what = OutsideChange.None;
            Change(d => what = d.CheckDisk());
            return (_document?.FullPath ?? "", what);
        });
    }

    public override string Title => "Input";

    public override string Icon => Icons.Gamepad2;

    public override bool HasOwnObjects => true;

    public override bool HasOwnProperties => true;

    private IReadOnlyList<Draft> Drafts => _document is { IsDirty: true } document ? [new Draft(InputMap.File, Save, document.FullPath, () => document.Committed)] : [];

    private EditorContext Context => _editor.ShellContext;

    private InputManager? Playing => Context.PlayMode.PlayScene?.Actions;

    public override void Show()
    {
        if (_document is null && !Open())
        {
            return;
        }

        var document = _document!;
        _file.Text = Path.GetFileName(InputMap.File) + (document.IsDirty ? " *" : "");
        _empty.IsVisible = document.Map.Actions.Count == 0;
        if (document.Find(_chosen) is null)
        {
            _chosen = document.Map.Actions.FirstOrDefault()?.Name;
        }

        ShowList(document.Map);
        ShowChosen(document);
        _rows.ForEach(r => r.Refresh());
    }

    public override void Frame()
    {
        if (_asks is not null)
        {
            AskGamepad();
        }

        foreach (var (name, (light, value)) in _live)
        {
            var action = Playing?.Actions.FirstOrDefault(a => a.Id == name);
            light.Background = action is { IsHeld: true } ? ShellTheme.Success : ShellTheme.Line;
            value.Text = action is not { IsHeld: true } || action.Kind == InputActionKind.Button ? ""
                : action.Kind == InputActionKind.Axis ? action.Value.ToString("0.00", CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{action.Vector.X:0.00}, {action.Vector.Y:0.00}");
        }
    }

    private bool Open()
    {
        if (Context is null)
        {
            return false;
        }

        try
        {
            _document = new InputMapDocument(Context.Session.Project.RootDirectory);
            (_message.IsVisible, _body.IsVisible) = (false, true);
            return true;
        }
        catch (Exception ex) when (ex is SerializationException or IOException or UnauthorizedAccessException)
        {
            // Shown until the file is mended; it is not written over.
            (_message.Text, _message.IsVisible, _body.IsVisible) = ($"{InputMap.File}: {ex.Message}", true, false);
            return false;
        }
    }

    private void ShowList(InputMap map)
    {
        var problems = map.Problems();
        var listed = string.Join('\n', map.Actions.Select(a => $"{a.Name}|{a.Kind}|{string.Join(' ', problems.Where(p => p.Action == a.Name).Select(p => p.Message))}"));
        if (listed == _listed)
        {
            // Not put together again for another choice: the list box is in the middle of telling about it.
            if (_list.SelectedItem is not ListBoxItem { Tag: string shown } || shown != _chosen)
            {
                _listing = true;
                _list.SelectedItem = _list.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag as string == _chosen);
                _listing = false;
            }

            return;
        }

        (_listed, _listing) = (listed, true);
        _live.Clear();
        // The items stay and say something else: a click that ends the typing of a name is on one of them.
        while (_list.Items.Count > map.Actions.Count)
        {
            _list.Items.RemoveAt(_list.Items.Count - 1);
        }

        while (_list.Items.Count < map.Actions.Count)
        {
            _list.Items.Add(new ListBoxItem { Padding = new Thickness(8, 4) });
        }

        foreach (var (action, item) in map.Actions.Zip(_list.Items.Cast<ListBoxItem>()))
        {
            var light = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = ShellTheme.Line, VerticalAlignment = VerticalAlignment.Center };
            var value = new TextBlock { FontSize = 11, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(light, "Lit while it is pressed in the game that plays");
            _live[action.Name] = (light, value);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { light, new TextBlock { Text = action.Name, FontSize = 13 } } };
            if (problems.Where(p => p.Action == action.Name).Select(p => p.Message).ToList() is { Count: > 0 } wrong)
            {
                var sign = new TextBlock { Text = Icons.TriangleAlert, FontFamily = ShellTheme.IconFont, FontSize = 12, Foreground = ShellTheme.Warning, VerticalAlignment = VerticalAlignment.Center };
                ToolTip.SetTip(sign, string.Join("\n", wrong));
                row.Children.Add(sign);
            }

            row.Children.Add(value);
            (item.Content, item.Tag) = (row, action.Name);
            if (action.Name == _chosen)
            {
                _list.SelectedItem = item;
            }
        }

        _listing = false;
    }

    /// <summary>The settings are put together again only when something else is on them: a field would lose the keyboard.</summary>
    private void ShowChosen(InputMapDocument document)
    {
        var action = document.Find(_chosen);
        var wrong = document.Map.Problems().Where(p => p.Action == _chosen).Select(p => p.Message).ToList();
        var built = action is null ? "" : $"{action.Kind}|{string.Join('\n', action.Bindings.Select(b => $"{b.Shape} {string.Join(',', b.Controls)}"))}|{_asks?.Place} {(_asks is { } asks ? action.Bindings.IndexOf(asks.Binding) : -1)}|{Playing?.IsRebound(action.Name)}|{string.Join('\n', wrong)}";
        if (built == _built && action == _builtFor)
        {
            return;
        }

        var keyboard = IsKeyboardFocusWithin;
        (_built, _builtFor) = (built, action);
        _rows.Clear();
        _settings.Children.Clear();
        _asking = null;
        if (keyboard && !IsKeyboardFocusWithin)
        {
            Focus(); // it was on a field that is gone, and Ctrl+Z is to work
        }

        if (action is null)
        {
            return;
        }

        Row(PropertyEditors.Text("Name", () => action.Name, name =>
        {
            var chosen = _chosen == action.Name;
            if (document.Rename(action, name))
            {
                _chosen = chosen ? action.Name : _chosen;
                Commit();
            }
        }).About(() => "Scripts ask for the action by this name: Input.Action(\"jump\").WasPressed. Change it there, too."));
        Row(PropertyEditors.Choice("Kind", Kinds, () => Kinds[(int)action.Kind], kind =>
        {
            InputMapDocument.SetKind(action, (InputActionKind)Array.IndexOf(Kinds, kind));
            Commit();
        }));
        foreach (var message in wrong)
        {
            _settings.Children.Add(new TextBlock { Text = message, Foreground = ShellTheme.Warning, FontSize = 12, Margin = new Thickness(18, 3, 6, 0), TextWrapping = TextWrapping.Wrap });
        }

        if (Playing is { } playing && playing.IsRebound(action.Name))
        {
            _settings.Children.Add(new TextBlock
            {
                Text = "The game that plays has other controls for this action: they were changed in it and are remembered. What is set here counts once they are reset.",
                Foreground = ShellTheme.Warning, FontSize = 12, Margin = new Thickness(18, 3, 6, 0), TextWrapping = TextWrapping.Wrap,
            });
            _settings.Children.Add(new WrapPanel { Margin = new Thickness(14, 4, 0, 0), Children = { Wide("Reset in the game", () => playing.ResetToDefaults(action.Name)) } });
        }

        _settings.Children.Add(new TextBlock { Text = "Controls", FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 14, 0, 4) });
        foreach (var binding in action.Bindings)
        {
            _settings.Children.Add(BindingBox(action, binding));
        }

        var more = new WrapPanel { Margin = new Thickness(14, 8, 0, 0) };
        foreach (var shape in InputBindingSet.ShapesFor(action.Kind))
        {
            more.Children.Add(Wide(shape switch
            {
                InputBindingShape.Pair => "Add two keys",
                InputBindingShape.Directions => "Add four directions",
                InputBindingShape.Stick => "Add a stick or movement",
                _ => action.Kind == InputActionKind.Button ? "Add a control" : "Add one control",
            }, () =>
            {
                var binding = new InputBindingSet(shape);
                action.Bindings.Add(binding);
                Commit();
                Ask((binding, 0));
            }));
        }

        _settings.Children.Add(more);
    }

    private Border BindingBox(InputActionDefinition action, InputBindingSet binding)
    {
        var controls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var places = binding.Shape switch
        {
            InputBindingShape.Pair => ["Less", "More"],
            InputBindingShape.Directions => ["Up", "Left", "Down", "Right"],
            _ => (string[])[""], // a stick's two directions are chosen as one
        };
        for (var i = 0; i < places.Length; i++)
        {
            var place = i;
            var control = ControlButton(binding, place);
            controls.Children.Add(places[i].Length == 0 ? control : new StackPanel
            {
                Margin = new Thickness(0, 0, 6, 0),
                Children = { new TextBlock { Text = places[i], FontSize = 10, Foreground = ShellTheme.Muted, Margin = new Thickness(2, 0) }, control },
            });
        }

        var remove = ShellTheme.IconButton(Icons.Trash2, "Remove", () =>
        {
            action.Bindings.Remove(binding);
            Commit();
        }, 24);
        remove.VerticalAlignment = VerticalAlignment.Top;
        SetDock(remove, Avalonia.Controls.Dock.Right);
        var body = new StackPanel { Children = { new DockPanel { Children = { remove, controls } } } };
        void Detail(PropertyRow row)
        {
            _rows.Add(row);
            body.Children.Add(row);
        }

        if (binding.Controls.Any(c => InputControls.IsAnalog(InputBindingSet.Split(c).Control)))
        {
            Detail(PropertyEditors.Number("Sensitivity", () => binding.Scale, v => Commit(() => binding.Scale = (float)v), 0.05).About(() => "What the value is multiplied by; below zero turns it around."));
        }

        if (binding.Controls.Any(c => InputBindingSet.Split(c) is { Device: "gamepad" } at && InputControls.IsAnalog(at.Control)))
        {
            Detail(PropertyEditors.Number("Dead zone", () => binding.DeadZone ?? GamepadState.StickDeadZone, v => Commit(() => binding.DeadZone = (float)Math.Clamp(v, 0, 0.95)), 0.01).About(() => "How far the stick or trigger may be off its rest before it counts, 0 to 1."));
        }

        if (binding.Shape == InputBindingShape.One && action.Kind is InputActionKind.Vector or InputActionKind.Delta)
        {
            Detail(PropertyEditors.Switch("Up and down", () => binding.Vertical, v => Commit(() => binding.Vertical = v)));
        }

        return new Border { Background = ShellTheme.Chrome, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 6), Margin = new Thickness(14, 0, 0, 6), Child = body };
    }

    private StackPanel ControlButton(InputBindingSet binding, int place)
    {
        var asked = _asks is { } asks && asks.Binding == binding && asks.Place == place;
        var (device, control) = InputBindingSet.Split(binding.Controls[place]);
        var button = new Button
        {
            Content = asked ? (binding.Shape == InputBindingShape.Stick ? "Push a stick..." : "Press a key or a button...") : control.Length == 0 ? "Choose" : InputControls.NameOf(device, control),
            FontSize = 12, MinWidth = 64, MinHeight = 24, Padding = new Thickness(8, 2), HorizontalContentAlignment = HorizontalAlignment.Center, Focusable = false,
            Foreground = control.Length == 0 && !asked ? ShellTheme.Muted : ShellTheme.Text, Background = asked ? ShellTheme.AccentSoft : ShellTheme.Line,
        };
        ToolTip.SetTip(button, asked ? "Escape: leave it as it was. A click here takes the mouse button." : $"{(control.Length == 0 ? "" : InputControls.NameOfDevice(device) + ". ")}Click, then press what it is to be");
        button.Click += (_, _) =>
        {
            if (!asked)
            {
                Ask((binding, place));
            }
        };
        if (asked)
        {
            _asking = button;
        }

        var list = ShellTheme.IconButton(Icons.ChevronDown, "Choose from a list", () => { }, 20);
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            Ask(null, rebuild: false);
            menu.Items.Clear();
            foreach (var item in Choices(binding, place))
            {
                menu.Items.Add(item);
            }
        };
        list.Flyout = menu;
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { button, list } };
    }

    private IEnumerable<Control> Choices(InputBindingSet binding, int place)
    {
        MenuItem Item(string device, string control)
        {
            var item = new MenuItem { Header = InputControls.NameOf(device, control) };
            item.Click += (_, _) => Commit(() => InputMapDocument.SetControl(binding, place, device, control));
            return item;
        }

        foreach (var device in InputControls.Devices)
        {
            var controls = binding.Shape == InputBindingShape.Stick ? InputControls.Of(device).Where(c => c.EndsWith('X')) : InputControls.Of(device);
            var item = new MenuItem { Header = InputControls.NameOfDevice(device) };
            foreach (var control in controls)
            {
                // Both ways of a stick have one name: as a single control it has to be said which.
                var choice = Item(device, control);
                if (binding.Shape != InputBindingShape.Stick && control[^1] is 'X' or 'Y' && control.Length > 1)
                {
                    choice.Header += control[^1] == 'X' ? ", left and right" : ", up and down";
                }

                item.Items.Add(choice);
            }

            if (item.Items.Count > 0)
            {
                yield return item;
            }
        }
    }

    /// <summary>The next key, button or push is for this place of a binding; null: for none.</summary>
    private void Ask((InputBindingSet Binding, int Place)? what, bool rebuild = true)
    {
        if (_asks is null && what is null)
        {
            return;
        }

        (_asks, _padRests) = (what, false);
        if (what is not null)
        {
            Focus();
        }

        if (rebuild)
        {
            Show();
        }
    }

    private void Answer(string device, string control)
    {
        if (_asks is not { } asks)
        {
            return;
        }

        InputMapDocument.SetControl(asks.Binding, asks.Place, device, control);
        // Of several directions the next one that has none is asked for by itself.
        var next = Array.FindIndex(asks.Binding.Controls, c => c.Length == 0);
        _asks = next >= 0 && asks.Binding.Shape != InputBindingShape.Stick ? (asks.Binding, next) : null;
        _padRests = false;
        Commit();
    }

    /// <summary>The gamepad is read by the engine's window. What is pushed when the question comes is not its answer.</summary>
    private void AskGamepad()
    {
        string? found = null;
        foreach (var reading in Context.Window.Input.GamepadReadings.OfType<GamepadReading>())
        {
            (string Control, float Value)[] analog =
            [
                ("LeftX", reading.LeftStick.X), ("LeftY", reading.LeftStick.Y), ("RightX", reading.RightStick.X), ("RightY", reading.RightStick.Y),
                ("LeftTrigger", reading.LeftTrigger), ("RightTrigger", reading.RightTrigger),
            ];
            found ??= Enum.GetValues<GamepadButton>().Where(b => (reading.Buttons & GamepadReading.Bit(b)) != 0).Select(b => b.ToString()).FirstOrDefault()
                ?? analog.Where(a => MathF.Abs(a.Value) >= Pushed).Select(a => a.Control).FirstOrDefault();
        }

        if (found is null)
        {
            _padRests = true;
        }
        else if (_padRests && (_asks?.Binding.Shape != InputBindingShape.Stick || found[^1] is 'X' or 'Y' && found.Length > 1))
        {
            Answer("gamepad", found);
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_asks is not { } asks)
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { IsPointerOver: false } typed && this.IsVisualAncestorOf(typed))
            {
                Focus(); // what was typed counts before what is clicked, for the buttons here take no keyboard
            }

            return;
        }

        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if (_asking is not null && _asking.Bounds.Contains(e.GetPosition((Visual)_asking.Parent!)) && asks.Binding.Shape != InputBindingShape.Stick
            && kind is PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.RightButtonPressed or PointerUpdateKind.MiddleButtonPressed)
        {
            e.Handled = true;
            Answer("mouse", kind switch { PointerUpdateKind.RightButtonPressed => "Right", PointerUpdateKind.MiddleButtonPressed => "Middle", _ => "Left" });
        }
        else
        {
            Ask(null);
        }
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (_asks is { } asks)
        {
            e.Handled = true;
            if (e.Key == Avalonia.Input.Key.Escape)
            {
                Ask(null);
            }
            else if (ShellKeyNames.Of(e) is var key and not Key.Unknown && asks.Binding.Shape != InputBindingShape.Stick)
            {
                Answer("keyboard", key.ToString());
            }

            return;
        }

        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S when control && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Save(),
            _ when e.Source is TextBox => null, // the field undoes its own typing
            Avalonia.Input.Key.Z when control && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Change(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y when control => () => Change(d => d.Redo()),
            Avalonia.Input.Key.Delete when !control => Delete,
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    private void NewAction()
    {
        Change(d => _chosen = d.Add("action", InputActionKind.Button).Name);
        Show();
        if (_settings.Children.OfType<PropertyRow>().FirstOrDefault()?.Children.OfType<TextBox>().FirstOrDefault() is { } name)
        {
            name.Focus(); // its name is the first thing to say
            name.SelectAll();
        }
    }

    private void Delete() => Change(d => d.Map.Actions.RemoveAll(a => a.Name == _chosen));

    private void Commit(Action change)
    {
        change();
        Commit();
    }

    private void Commit() => Change(_ => { });

    private void Change(Action<InputMapDocument> change)
    {
        if (_document is not { } document)
        {
            return;
        }

        var (map, before) = (document.Map, document.Committed);
        change(document);
        document.Commit();
        if (document.Map != map)
        {
            (_asks, _built) = (null, null); // the objects of the settings are gone
        }

        if (document.Committed != before)
        {
            Playing?.Declare(document.Map.Actions);
        }

        Show();
    }

    private bool Save()
    {
        (TopLevel.GetTopLevel(this) as ICommitsTyped)?.CommitTyped();
        try
        {
            if (_document is { } document)
            {
                _editor.KeepOutsideVersion(document.Disk, document.FullPath);
                document.Save();
            }

            _message.IsVisible = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (_message.Text, _message.IsVisible) = (ex.Message, true);
            EditorLog.ActionFailed(Context.Logger, ex, $"Save {InputMap.File}");
            return false;
        }
    }

    private void Row(PropertyRow row)
    {
        _rows.Add(row);
        _settings.Children.Add(row);
    }

    private static Button Wide(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, MinHeight = 24, Padding = new Thickness(10, 3), Margin = new Thickness(0, 0, 6, 0), Focusable = false };
        button.Click += (_, _) => click();
        return button;
    }
}
