// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Runtime;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Animator;

/// <summary>
/// The Animator tab, in place of the ImGui window: edits an animator controller (<c>.brlsanimator</c>) as a graph,
/// parameters on the left and the selection's inspector on the right. A controller opened from the Project panel or
/// Properties brings the tab to the front. Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and redo; each finished edit is one
/// undo step.
/// </summary>
internal sealed class AnimatorView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly EditSteps _steps;
    private readonly AnimatorSelection _selection = new();
    private readonly AnimatorGraph _graph;
    private readonly AnimatorParameters _parameters;
    private readonly AnimatorInspector _inspector;
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _problems = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(8, 0), TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly TextBlock _message = new() { Foreground = ShellTheme.Muted, Margin = new Thickness(8), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly EmptyState _empty;
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,320") };
    private readonly ComboBox _model = new() { PlaceholderText = "Where the clips are...", HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
    private readonly ToolBar _toolbar = new() { Margin = new Thickness(4, 3), IsVisible = false };
    private const string SpriteAnimations = "Sprite animations";
    private AnimatorControllerDocument? _document;
    private Guid? _asset;
    private IReadOnlyList<AnimatorClip> _clips = [];
    private Guid? _source; // the model the clips are of; null: the project's sprite animations
    private bool _front;

    public AnimatorView(EditorApp editor)
    {
        _editor = editor;
        _steps = new EditSteps(this, () => _document?.Commit());
        _graph = new AnimatorGraph(_selection, () => _clips) { Edited = Edited };
        _parameters = new AnimatorParameters(Edited);
        _inspector = new AnimatorInspector(_selection, () => _clips, () => _source is null, Edited);
        _model.DropDownOpened += (_, _) => _model.ItemsSource = Models().Select(m => m.Path).Prepend(SpriteAnimations).ToList();
        _model.SelectionChanged += (_, _) =>
        {
            if (_model.SelectedIndex == 0)
            {
                (_source, _clips) = (null, SpriteClips());
            }
            else if (_model.SelectedIndex > 0 && Models().ElementAtOrDefault(_model.SelectedIndex - 1) is { } model)
            {
                (_source, _clips) = (model.Guid, LoadClips(model.Guid));
            }
        };
        _toolbar.AddFile(_file, () => Save(), () => Reselect(d => d.Undo()), () => Reselect(d => d.Redo()))
            .Add(ShellTheme.IconButton(Icons.Scan, "Frame all states", _graph.Frame, 28), rank: 1)
            .Add(_model, rank: 2, full: 220, least: 110, word: "Where the clips are", menu: () => [.. Models().Select(m => m.Path).Prepend(SpriteAnimations).Select((name, i) => new MenuEntry(name, Action: () => ChooseModel(i), Checked: name == _model.SelectedItem as string))])
            .Add(_problems, rank: 3, least: 50);
        var parameters = new ScrollViewer { Content = _parameters };
        var inspector = new ScrollViewer { Content = _inspector };
        Grid.SetColumn(_graph, 1);
        Grid.SetColumn(inspector, 2);
        _body.Children.AddRange([parameters, _graph, inspector]);
        SetDock(_toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        _message.IsVisible = false;
        _body.IsVisible = false;
        _empty = EmptyState.OfFiles(editor, Icons.Workflow, "No animator controller is open.", Borealise.Engine.Serialization.AssetTypes.AnimatorController, "New animator controller", (actions, folder) => actions.CreateAnimatorController(folder));
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([_toolbar, _message, _empty, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        _selection.Changed += _graph.InvalidateVisual;
        editor.ShellDrafts.Add(() => Drafts);
        editor.ShellDiskChecks.Add(() =>
        {
            var what = OutsideChange.None;
            Reselect(d => what = d.CheckDisk());
            return (_document?.FullPath ?? "", what);
        });
        editor.ShellMoved.Add((from, to) =>
        {
            if (_document is { } document && EditorFiles.After(document.FullPath, from, to) is { } now)
            {
                document.MovedTo(now);
            }
        });
    }

    public override string Title => "Animator";

    public override bool HasOwnObjects => true;

    public override string Icon => Icons.Workflow;

    public override IReadOnlyList<Draft> Drafts => _document is { IsDirty: true } document ? [new Draft(Path.GetFileName(document.FullPath), Save, document.FullPath, () => document.Committed)] : [];

    private EditorContext Context => _editor.ShellContext;

    public override IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> OpenFiles => _document is { } open ? [new(open.FullPath)] : [];

    public override void Reopen(IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> files) => Context.OpenAnimatorRequest = files[^1].File;

    public override void CloseFiles()
    {
        (_document, _asset, _graph.Document) = (null, null, null);
        _selection.Select(null, false, null);
        (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (false, false, false);
    }

    private void ChooseModel(int index)
    {
        _model.ItemsSource = Models().Select(m => m.Path).Prepend(SpriteAnimations).ToList();
        _model.SelectedIndex = index;
    }

    public override bool WantsFront()
    {
        if (Context?.OpenAnimatorRequest is { } path)
        {
            Context.OpenAnimatorRequest = null;
            _editor.GuardDrafts(path == _document?.FullPath ? [] : Drafts, () => Open(path));
        }

        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        _empty.Show(_document is null);
        if (_document is not { } document)
        {
            return;
        }

        ToolBar.ShowFile(_file, document.FullPath, document.IsDirty);
        var problems = document.Problems;
        _problems.Text = problems.Count == 0 ? "Valid" : Words.Count(problems.Count, "problem");
        _problems.Foreground = problems.Count == 0 ? ShellTheme.Muted : ShellTheme.Error;
        ToolTip.SetTip(_problems, problems.Count == 0 ? null : string.Join("\n", problems));
        if (_source is null)
        {
            _clips = SpriteClips(); // one may be new
        }

        _graph.Playing = PlayingStates();
        _graph.InvalidateVisual();
        _parameters.Show(document);
        _inspector.Show(document);
    }

    private void Open(string fullPath)
    {
        _front = true;
        if (_document is { IsDirty: true } open && open.FullPath == fullPath)
        {
            return; // it is open already: back to it, with what was changed
        }

        try
        {
            _document = new AnimatorControllerDocument(fullPath);
            var assets = Context.Session.Assets;
            _asset = assets.TryGetGuid(Path.GetRelativePath(assets.AssetsDirectory, fullPath).Replace('\\', '/'), out var guid) ? guid : null;
            _selection.Select(null, false, null);
            _graph.Document = _document;
            var models = Models();
            _model.ItemsSource = models.Select(m => m.Path).Prepend(SpriteAnimations).ToList();
            if (_document.IsForSprites || (models.Count == 0 && _document.States.TrueForAll(s => s.Clip.Length == 0)))
            {
                (_source, _model.SelectedIndex) = (null, 0);
            }
            else if (_source is null)
            {
                (_source, _clips, _model.SelectedIndex) = (Guid.Empty, [], -1); // a model's: the names can be typed
            }

            _graph.Frame();
            (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (true, true, false);
        }
        catch (Exception ex) when (ex is SerializationException or IOException or UnauthorizedAccessException)
        {
            Fail($"{Path.GetFileName(fullPath)}: {ex.Message}", ex, $"Open animator controller {fullPath}");
        }
    }

    private void Edited()
    {
        _steps.Edited();
        _graph.InvalidateVisual();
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

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(ex.Message, ex, $"Save animator controller {_document?.FullPath}");
            return false;
        }
    }

    /// <summary>Undo and redo rebuild the objects: the selected state follows by name.</summary>
    private void Reselect(Action<AnimatorControllerDocument> change)
    {
        if (_document is not { } document)
        {
            return;
        }

        var state = _selection.State?.Name;
        change(document);
        _selection.Select(state is null ? null : document.FindState(state), false, null);
        _graph.InvalidateVisual();
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S => () => Save(),
            _ when e.Source is TextBox => null, // the field undoes its own typing
            Avalonia.Input.Key.Z when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Reselect(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y => () => Reselect(d => d.Redo()),
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    private void Fail(string message, Exception ex, string action)
    {
        (_message.Text, _message.Foreground, _message.IsVisible) = (message, ShellTheme.Error, true);
        EditorLog.ActionFailed(Context.Logger, ex, action);
    }

    private List<Borealise.Engine.Assets.AssetRecord> Models() =>
        [.. Context.Session.Assets.Assets.Where(a => a.Type == AssetTypes.Model).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase)];

    private List<AnimatorClip> SpriteClips() => [.. Context.Session.Assets.Assets.Where(a => a.Type == AssetTypes.Animation).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase)
        .Select(a => new AnimatorClip(Path.ChangeExtension(a.Path, null).Replace('\\', '/'), new AssetRef(a.Guid).ToString()))];

    private IReadOnlyList<AnimatorClip> LoadClips(Guid model)
    {
        try
        {
            return [.. new ModelWorkflow(Context.Session.Assets, model).Load()?.Animations.Select(a => new AnimatorClip(a.Name, a.Name)) ?? []];
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException)
        {
            Fail(ex.Message, ex, "Load the model's clips");
            return [];
        }
    }

    /// <summary>During Play Mode: the states controllers of this asset are in, with how far they played.</summary>
    private Dictionary<string, float> PlayingStates()
    {
        var states = new Dictionary<string, float>(StringComparer.Ordinal);
        if (_asset is { } asset && Context.PlayMode.PlayScene is { } scene)
        {
            foreach (var controller in scene.FindObjectsOfType<SpriteAnimatorController>().Concat<AnimatorStates>(scene.FindObjectsOfType<ModelAnimatorController>()).Where(c => c.Controller.Guid == asset && c.CurrentState is not null))
            {
                states[controller.CurrentState!] = controller.NormalizedTime;
            }
        }

        return states;
    }
}
