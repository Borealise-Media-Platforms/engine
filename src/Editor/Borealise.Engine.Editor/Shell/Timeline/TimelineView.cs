// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Timeline;

/// <summary>
/// The Timeline tab under the scene: the <see cref="Cutscene"/> of the selected object, or the scene's first one. Its steps are bars, the
/// selected one has its settings on the right. Play shows the whole scene without starting the game; dragging in the ruler shows a moment.
/// </summary>
internal sealed class TimelineView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly TimelineLanes _lanes = new();
    private readonly StackPanel _settings = new() { Margin = new Thickness(6) };
    private readonly List<Action> _refreshes = [];
    private readonly TextBlock _note = new() { FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(8, 6), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _what = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
    private readonly StackPanel _toolbar = new() { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(4, 3) };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("*,4,320") };
    private readonly Button _create = new() { Content = "Make a cutscene", FontSize = 12, Margin = new Thickness(8, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _play;
    private readonly Stopwatch _clock = new();
    private Guid? _shown;
    private int _index = -1;
    private object? _shownSettings;
    private bool _front, _fits;

    public TimelineView(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        _lanes.SelectionChanged = () => _index = _lanes.Cutscene is { } c && _lanes.Selected is { } s ? c.Steps.IndexOf(s) : -1;
        _lanes.Edited = () => Context.Changed("Edit Cutscene");
        _lanes.Looks = moment =>
        {
            _clock.Reset();
            if (moment is { } at && _lanes.Cutscene is { } cutscene && !Context.PlayMode.IsPlaying)
            {
                Preview.Look(cutscene, at);
            }
            else
            {
                Preview.PutBack();
            }

            ShowMoment();
        };
        _create.Click += (_, _) => Create();
        var add = new Button { Content = "+ Step", FontSize = 12, Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center };
        var menu = new MenuFlyout();
        foreach (var action in Enum.GetValues<CutsceneAction>())
        {
            var item = new MenuItem { Header = $"{action}: {About(action)}" };
            item.Click += (_, _) => Add(action);
            menu.Items.Add(item);
        }

        add.Flyout = menu;
        _play = ShellTheme.IconButton(Icons.Play, "Look at the whole scene, without starting the game", PlayOrStop, 28);
        _toolbar.Children.AddRange([_play, add, ShellTheme.IconButton(Icons.Copy, "Copy the selected step", CopyStep, 28), ShellTheme.IconButton(Icons.Trash2, "Delete the selected step", Delete, 28), _what]);
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        var lanes = new ScrollViewer { Content = _lanes };
        var settings = new ScrollViewer { Content = _settings };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(settings, 2);
        _body.Children.AddRange([lanes, splitter, settings]);
        lanes.SizeChanged += (_, e) => _lanes.MinHeight = Math.Max(0, e.NewSize.Height - 1);
        SetDock(_toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_note, Avalonia.Controls.Dock.Top);
        SetDock(_create, Avalonia.Controls.Dock.Top);
        Children.AddRange([_toolbar, _note, _create, _body]);
        _lanes.KeyDown += (_, e) =>
        {
            if (e.Key is Avalonia.Input.Key.Delete or Avalonia.Input.Key.Space)
            {
                (e.Key == Avalonia.Input.Key.Delete ? (Action)Delete : PlayOrStop)();
                e.Handled = true;
            }
        };
        DetachedFromVisualTree += (_, _) => Stop();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !IsVisible)
            {
                Stop(); // another tab is in front
            }
        };
    }

    public override string Title => "Timeline";

    public override string Icon => Icons.Clapperboard;

    private EditorContext Context => _editor.ShellContext;

    private CutscenePreview Preview => Context.Session.Preview;

    public override bool WantsFront()
    {
        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        var cutscene = Find();
        if (cutscene != _lanes.Cutscene)
        {
            if (_clock.IsRunning)
            {
                Stop();
            }

            // undo builds the scene anew: the same step of the same cutscene stays selected
            var index = cutscene?.Id == _shown ? _index : -1;
            _fits |= cutscene?.Id != _shown;
            (_lanes.Cutscene, _shown) = (cutscene, cutscene?.Id);
            _lanes.Select(cutscene is not null && index >= 0 && index < cutscene.Steps.Count ? cutscene.Steps[index] : null);
        }

        var playing = Context.PlayMode.IsPlaying;
        (_body.IsVisible, _toolbar.IsVisible, _create.IsVisible) = (cutscene is not null, cutscene is not null, cutscene is null && !playing);
        _toolbar.IsEnabled = _settings.IsEnabled = !playing;
        _note.IsVisible = cutscene is null;
        _note.Text = "A cutscene plays by itself: people walk, the camera looks around, something is said and heard.";
        if (cutscene is null)
        {
            return;
        }

        if (playing)
        {
            _lanes.Moment = cutscene.IsPlaying ? cutscene.Time : null;
        }

        _lanes.Height = TimelineLanes.HeightOf(cutscene.Steps.Count);
        _what.Text = Preview.Caption.Length > 0 ? $"\u201C{Preview.Caption}\u201D" : $"{cutscene.GameObject.Name}, {cutscene.Length:0.0} s";
        if (_fits && _lanes.Bounds.Width > 0)
        {
            _lanes.Fit();
            _fits = false;
        }

        _lanes.InvalidateVisual();
        ShowSettings(cutscene);
    }

    public override void Frame()
    {
        if (!_clock.IsRunning || _lanes.Cutscene is not { IsDestroyed: false } cutscene)
        {
            return;
        }

        var time = (float)_clock.Elapsed.TotalSeconds;
        if (time >= cutscene.Length || Context.PlayMode.IsPlaying)
        {
            Stop();
        }
        else
        {
            Preview.Look(cutscene, time);
            ShowMoment();
        }
    }

    private Cutscene? Find()
    {
        var scene = Context.PlayMode.ActiveScene;
        return Context.Session.Selection.Resolve(scene)?.GetComponent<Cutscene>()
            ?? scene.FindObjectsOfType<Cutscene>().FirstOrDefault(c => c.Id == _shown) ?? scene.FindObjectsOfType<Cutscene>().FirstOrDefault();
    }

    private void Create()
    {
        var thing = Context.CreateGameObject("Cutscene");
        thing.AddComponent<Cutscene>();
        Context.Changed("Make a Cutscene");
        _front = true;
    }

    private void Add(CutsceneAction action)
    {
        if (_lanes.Cutscene is not { } cutscene)
        {
            return;
        }

        var chosen = Context.Session.Selection.Resolve(cutscene.GameObject.Scene);
        var step = new CutsceneStep { Action = action, At = _lanes.Selected?.End ?? cutscene.Length, Target = chosen == cutscene.GameObject ? _lanes.Selected?.Target : chosen };
        step.Seconds = step.Lasts ? action == CutsceneAction.Say ? 2.5f : 1f : 0f;
        step.Number = action switch { CutsceneAction.Turn => 90f, CutsceneAction.Fade or CutsceneAction.Camera => 0f, _ => 1f };
        if (cutscene.TargetOf(step) is { } target && action is CutsceneAction.Move or CutsceneAction.Camera)
        {
            step.Place = cutscene.TargetOf(step)!.Transform.Position;
        }

        if (action == CutsceneAction.Say)
        {
            step.Text = "...";
        }

        cutscene.Steps.Add(step);
        _lanes.Select(step);
        Context.Changed("Add a Step");
    }

    private void CopyStep()
    {
        if (_lanes.Cutscene is { } cutscene && _lanes.Selected is { } s)
        {
            var copy = new CutsceneStep { Action = s.Action, At = s.End, Seconds = s.Seconds, Target = s.Target, Place = s.Place, Number = s.Number, Text = s.Text, Asset = s.Asset, Ease = s.Ease };
            cutscene.Steps.Insert(cutscene.Steps.IndexOf(s) + 1, copy);
            _lanes.Select(copy);
            Context.Changed("Copy a Step");
        }
    }

    private void Delete()
    {
        if (_lanes.Cutscene is { } cutscene && _lanes.Selected is { } step && !Context.PlayMode.IsPlaying)
        {
            cutscene.Steps.Remove(step);
            _lanes.Select(null);
            Context.Changed("Delete a Step");
        }
    }

    private void PlayOrStop()
    {
        if (_clock.IsRunning)
        {
            Stop();
        }
        else if (_lanes.Cutscene is { Steps.Count: > 0 } && !Context.PlayMode.IsPlaying)
        {
            _clock.Restart();
        }
    }

    private void Stop()
    {
        _clock.Reset();
        Context?.Session.Preview.PutBack();
        ShowMoment();
    }

    private void ShowMoment()
    {
        _lanes.Moment = Context?.Session.Preview is { Shown: not null } preview ? preview.Time : null;
        _lanes.InvalidateVisual();
    }

    private void ShowSettings(Cutscene cutscene)
    {
        var step = _lanes.Selected;
        object key = (cutscene, step, step?.Action);
        if (!key.Equals(_shownSettings))
        {
            _shownSettings = key;
            _settings.Children.Clear();
            _refreshes.Clear();
            if (step is null)
            {
                _settings.Children.Add(new TextBlock { Text = "Select a step, or add one with + Step. Drag bars to other moments and their right edge to another length; drag in the ruler to look at a moment.", FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            }
            else
            {
                Build(cutscene, step);
            }
        }

        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build(Cutscene cutscene, CutsceneStep step)
    {
        void Put(PropertyRow row)
        {
            _refreshes.Add(row.Refresh);
            _settings.Children.Add(row);
        }

        void Edit(Action change)
        {
            change();
            Context.Changed("Edit Cutscene");
        }

        var action = step.Action;
        Put(PropertyEditors.Choice("Action", Enum.GetNames<CutsceneAction>(), () => step.Action.ToString(), v => Edit(() => step.Action = Enum.Parse<CutsceneAction>(v))));
        Put(PropertyEditors.Number("At (s)", () => step.At, v => Edit(() => step.At = (float)Math.Max(0, v)), 0.05));
        if (step.Lasts)
        {
            Put(PropertyEditors.Number("Seconds", () => step.Seconds, v => Edit(() => step.Seconds = (float)Math.Max(0, v)), 0.05));
        }

        if (action is not (CutsceneAction.Say or CutsceneAction.Remember or CutsceneAction.Tell))
        {
            var nobody = action == CutsceneAction.Camera ? "(the place below)" : $"({cutscene.GameObject.Name})";
            Put(PropertyEditors.Pick(action == CutsceneAction.Camera ? "Looks at" : "Who", () => [(nobody, null), .. cutscene.GameObject.Scene.GameObjects.Select(o => (o.Name, (object?)o))], () => step.Target?.Name ?? nobody, v => Edit(() => step.Target = v as GameObject)));
        }

        if (action is CutsceneAction.Move or CutsceneAction.Camera)
        {
            Put(PropertyEditors.Vector("Place", 3, () => [step.Place.X, step.Place.Y, step.Place.Z], v => Edit(() => step.Place = new Mathematics.Vector3((float)v[0], (float)v[1], (float)v[2])), 0.1));
            var take = new Button { Content = "Take the place of the object selected in the scene", FontSize = 11, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2) };
            take.Click += (_, _) =>
            {
                Preview.PutBack();
                if (Context.Session.Selection.Resolve(cutscene.GameObject.Scene) is { } chosen)
                {
                    Edit(() => step.Place = chosen.Transform.Position);
                }
            };
            _settings.Children.Add(take);
        }

        var number = action switch
        {
            CutsceneAction.Scale => "Times its size",
            CutsceneAction.Turn => "Degrees",
            CutsceneAction.Fade => "Seen (0 to 1)",
            CutsceneAction.Camera => "View (0: as it is)",
            CutsceneAction.Remember => "Number",
            _ => null,
        };
        if (number is not null)
        {
            Put(PropertyEditors.Number(number, () => step.Number, v => Edit(() => step.Number = (float)v), action == CutsceneAction.Turn ? 1 : 0.05));
        }

        if (action is CutsceneAction.Say or CutsceneAction.Remember or CutsceneAction.Tell)
        {
            Put(PropertyEditors.Text(action == CutsceneAction.Say ? "Text" : "Name", () => step.Text, v => Edit(() => step.Text = v)));
        }

        if (action is CutsceneAction.Sound or CutsceneAction.Animate)
        {
            var type = action == CutsceneAction.Sound ? AssetTypes.Audio : AssetTypes.Animation;
            var assets = Context.Session.Assets;
            Put(PropertyEditors.Pick(action == CutsceneAction.Sound ? "Sound" : "Animation",
                () => [.. assets.Assets.Where(a => a.Type == type).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)new AssetRef(a.Guid)))],
                () => assets.TryGetPath(step.Asset.Guid, out var path) ? Path.GetFileName(path) : "(none)", v => Edit(() => step.Asset = v is AssetRef asset ? asset : AssetRef.None)));
        }

        if (step.Lasts && action != CutsceneAction.Say)
        {
            Put(PropertyEditors.Choice("Ease", Enum.GetNames<Ease>(), () => step.Ease.ToString(), v => Edit(() => step.Ease = Enum.Parse<Ease>(v))));
        }

        _settings.Children.Add(new TextBlock { Text = About(action), FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 6) });
    }

    private static string About(CutsceneAction action) => action switch
    {
        CutsceneAction.Move => "goes to a place",
        CutsceneAction.Scale => "grows or shrinks",
        CutsceneAction.Turn => "turns",
        CutsceneAction.Fade => "becomes see-through or comes back",
        CutsceneAction.Camera => "the camera goes to somebody or to a place, and nearer or further",
        CutsceneAction.Say => "text at the bottom of the screen",
        CutsceneAction.Sound => "plays a sound",
        CutsceneAction.Animate => "plays an animation",
        CutsceneAction.Show => "is there from now on",
        CutsceneAction.Hide => "is gone from now on",
        CutsceneAction.Remember => "sets a name in the story",
        _ => "tells a script (Cutscene.Happened)",
    };
}
