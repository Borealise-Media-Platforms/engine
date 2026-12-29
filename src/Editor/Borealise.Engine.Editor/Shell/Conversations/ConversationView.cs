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
using Newtonsoft.Json.Linq;
using EngineVector2 = Borealise.Engine.Mathematics.Vector2;

namespace Borealise.Engine.Editor.Shell.Conversations;

/// <summary>
/// The Conversations tab: a conversation's text file as a graph, the lines of the selected part beside it, and a try-out that holds the
/// conversation right here. A conversation opened from the Project panel brings the tab to the front. Ctrl+S saves, Ctrl+Z and Ctrl+Y undo.
/// </summary>
internal sealed class ConversationView : ShellPanel
{
    private const string PlacesKey = Build.ScriptImporter.ConversationPlaces;
    private readonly EditorApp _editor;
    private readonly ConversationGraph _graph = new();
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _problems = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(8, 0), TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly TextBlock _message = new() { Foreground = ShellTheme.Muted, Margin = new Thickness(8), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly EmptyState _empty;
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("*,4,380"), IsVisible = false };
    private readonly TextBox _name = new() { FontSize = 13, MinHeight = 0, PlaceholderText = "Name of the part" };
    private readonly TextBox _lines = new() { FontSize = 12, FontFamily = ShellTheme.CodeFont, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, MinHeight = 160 };
    private readonly StackPanel _trying = new() { Spacing = 6, Margin = new Thickness(0, 8) };
    private readonly ToolBar _toolbar = new() { Margin = new Thickness(4, 3), IsVisible = false };
    private ConversationDocument? _document;
    private Guid _asset;
    private Conversation? _talk;
    private bool _front, _showing;

    public ConversationView(EditorApp editor)
    {
        _editor = editor;
        _graph.SelectionChanged = ShowPart;
        _graph.Edited = moved =>
        {
            _document?.Commit();
            if (moved)
            {
                KeepPlaces();
            }

            ShowPart();
        };
        _name.LostFocus += (_, _) => Rename();
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Rename();
            }
        };
        _lines.TextChanged += (_, _) =>
        {
            if (!_showing && _graph.Selected is { } part)
            {
                ConversationDocument.SetText(part, _lines.Text ?? "");
                _graph.InvalidateVisual();
            }
        };
        _lines.LostFocus += (_, _) => _document?.Commit();

        _toolbar.AddFile(_file, () => Save(), () => Step(d => d.Undo()), () => Step(d => d.Redo()))
            .Add(ShellTheme.IconButton(Icons.Scan, "Show all parts", _graph.Frame, 28), rank: 1)
            .Add(ShellTheme.IconButton(Icons.Play, "Try it from the beginning", () => Try(""), 28), rank: 3)
            .Add(_problems, rank: 2, least: 50);
        var add = new WrapPanel { Margin = new Thickness(0, 4) };
        foreach (var (label, line) in new[] { ("Says", "Somebody: ..."), ("Answer", "* ... -> end"), ("Go to", "-> end"), ("Remember", "set something"), ("Give", "give something 1"), ("Take", "take something 1"), ("Only if", "[something] Somebody: ...") })
        {
            add.Children.Add(Small("+ " + label, () => Insert(line)));
        }

        var side = new StackPanel { Margin = new Thickness(8) };
        side.Children.AddRange([_name, new TextBlock { Text = "One line, one thing. What each means: docs/engine/story.md", FontSize = 11, Foreground = ShellTheme.Muted, Margin = new Thickness(0, 4) }, add, _lines, Small("Try it from here", () => Try(_graph.Selected?.Name ?? "")), _trying]);
        var scroll = new ScrollViewer { Content = side };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(scroll, 2);
        _body.Children.AddRange([_graph, splitter, scroll]);
        SetDock(_toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        _message.IsVisible = false;
        _empty = EmptyState.OfFiles(editor, Icons.MessageSquare, "No conversation is open.", Borealise.Engine.Serialization.AssetTypes.Text, "New conversation", (actions, folder) => actions.CreateConversation(folder), full => new FileInfo(full).Length < 1 << 20 && Conversation.IsConversation(File.ReadAllText(full)));
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([_toolbar, _message, _empty, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        editor.ShellDrafts.Add(() => Drafts);
    }

    public override string Title => "Conversations";

    public override bool HasOwnObjects => true;

    public override string Icon => Icons.MessageSquare;

    public override IReadOnlyList<Draft> Drafts => _document is { IsDirty: true } document && Context.Session.Assets.Get(_asset) is not null ? [new Draft(FileName, Save, Context.Session.Assets.FullPath(_asset), () => document.Text)] : [];

    private EditorContext Context => _editor.ShellContext;

    private string FileName => Context.Session.Assets.TryGetPath(_asset, out var path) ? Path.GetFileName(path) : "a deleted file";

    public override IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> OpenFiles => _document is not null && Context.Session.Assets.Get(_asset) is not null ? [new(Context.Session.Assets.FullPath(_asset))] : [];

    public override void Reopen(IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> files)
    {
        var assets = Context.Session.Assets;
        if (assets.TryGetGuid(Path.GetRelativePath(assets.AssetsDirectory, files[^1].File).Replace('\\', '/'), out var asset))
        {
            Context.OpenConversationRequest = asset;
        }
    }

    public override void CloseFiles()
    {
        Stop();
        (_document, _asset, _graph.Document) = (null, Guid.Empty, null);
        _graph.Select(null);
        (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (false, false, false);
    }

    public override bool WantsFront()
    {
        if (Context?.OpenConversationRequest is { } asset)
        {
            Context.OpenConversationRequest = null;
            _editor.GuardDrafts(asset == _asset ? [] : Drafts, () => Open(asset));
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

        ToolBar.ShowFile(_file, FileName, document.IsDirty);
        var problems = document.Problems;
        _problems.Text = problems.Count == 0 ? "" : problems.Count == 1 ? problems[0] : $"{problems.Count} problems";
        _problems.Foreground = ShellTheme.Error;
        ToolTip.SetTip(_problems, problems.Count == 0 ? null : string.Join("\n", problems));
    }

    private void Open(Guid asset)
    {
        _front = true;
        if (asset == _asset && _document is { IsDirty: true })
        {
            return; // it is open, with changes
        }

        try
        {
            var assets = Context.Session.Assets;
            var places = (assets.GetSettings(asset)[PlacesKey] as JObject)?.Properties().Where(p => p.Value is JArray { Count: 2 }).ToDictionary(p => p.Name, p => new EngineVector2((float)p.Value[0]!, (float)p.Value[1]!), StringComparer.Ordinal);
            _document = new ConversationDocument(File.ReadAllText(assets.FullPath(asset)), places);
            (_asset, _graph.Document) = (asset, _document);
            _graph.Select(_document.Parts[0]);
            _graph.Frame();
            Stop();
            ShowPart();
            (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (true, true, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException or FormatException or ArgumentException)
        {
            Fail(ex, "Open the conversation");
        }
    }

    private void ShowPart()
    {
        var part = _graph.Selected;
        _showing = true;
        (_name.Text, _name.IsEnabled) = (part is null ? "" : part.Name.Length == 0 ? "Beginning" : part.Name, part is { Name.Length: > 0 });
        _lines.IsEnabled = part is not null;
        if (_lines.Text != (part?.Text ?? ""))
        {
            _lines.Text = part?.Text ?? "";
        }

        _showing = false;
        _graph.InvalidateVisual();
    }

    private void Rename()
    {
        if (_document is { } document && _graph.Selected is { Name.Length: > 0 } part && (_name.Text ?? "") != part.Name)
        {
            document.Rename(part, _name.Text ?? "");
            document.Commit();
            ShowPart();
        }
    }

    /// <summary>A new line after the one the caret is in.</summary>
    private void Insert(string line)
    {
        if (_document is null || _graph.Selected is null)
        {
            return;
        }

        var text = (_lines.Text ?? "").Replace("\r", "", StringComparison.Ordinal);
        var at = _lines.IsKeyboardFocusWithin || _lines.CaretIndex > 0 ? Math.Min(_lines.CaretIndex, text.Length) : text.TrimEnd('\n').Length;
        var end = text.IndexOf('\n', at) is >= 0 and var found ? found : text.Length;
        _lines.Text = text[..end] + (end > 0 ? "\n" : "") + line + (end < text.Length ? text[end..] : "\n");
        _lines.CaretIndex = end + 1 + line.Length;
        _lines.Focus();
        _document.Commit();
    }

    private bool Save()
    {
        (TopLevel.GetTopLevel(this) as ICommitsTyped)?.CommitTyped();
        if (_document is not { } document)
        {
            return true;
        }

        try
        {
            if (!Context.Session.Assets.TryGetPath(_asset, out var path))
            {
                throw new IOException("the file is not in the project anymore");
            }

            document.Commit();
            Context.Session.Assets.WriteText(path, document.Text);
            document.Saved();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(ex, "Save the conversation");
            return false;
        }
    }

    private void KeepPlaces()
    {
        try
        {
            var settings = Context.Session.Assets.GetSettings(_asset);
            settings[PlacesKey] = new JObject(_document!.Parts.DistinctBy(p => p.Name).Select(p => new JProperty(p.Name, new JArray(MathF.Round(p.Position.X), MathF.Round(p.Position.Y)))));
            Context.Session.Assets.UpdateSettings(_asset, settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            Fail(ex, "Keep the places of the boxes");
        }
    }

    private void Step(Action<ConversationDocument> change)
    {
        if (_document is { } document)
        {
            var name = _graph.Selected?.Name;
            change(document);
            _graph.Select(name is null ? null : document.Find(name));
            ShowPart();
        }
    }

    /// <summary>Holds the conversation in the panel, with a story of its own.</summary>
    private void Try(string part)
    {
        if (_document is not { } document || Context.PlayMode.IsPlaying)
        {
            return; // the running game has the story
        }

        Story.Begin();
        _talk = new Conversation(document.Text, FileName, part);
        ShowTalk();
    }

    private void Stop()
    {
        _talk = null;
        _graph.Talking = null;
        _trying.Children.Clear();
    }

    private void ShowTalk()
    {
        _trying.Children.Clear();
        if (_talk is not { } talk)
        {
            return;
        }

        if (talk.Over)
        {
            _trying.Children.Add(new TextBlock { Text = "The conversation is over.", Foreground = ShellTheme.Muted, FontSize = 12 });
        }
        else
        {
            _trying.Children.Add(new TextBlock { Text = talk.Speaker, FontWeight = Avalonia.Media.FontWeight.SemiBold });
            _trying.Children.Add(new TextBlock { Text = talk.Text, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            for (var i = 0; i < talk.Answers.Count; i++)
            {
                var index = i;
                _trying.Children.Add(Small(talk.Answers[i].Text, () => Go(t => t.Answer(index))));
            }

            if (talk.Answers.Count == 0)
            {
                _trying.Children.Add(Small("Go on", () => Go(t => t.Next())));
            }
        }

        var known = Story.Values.Count == 0 ? "" : "Remembered: " + string.Join(", ", Story.Values.Select(v => v.Value == 1 ? v.Key : $"{v.Key} {v.Value}"));
        _trying.Children.Add(new TextBlock { Text = known, Foreground = ShellTheme.Muted, FontSize = 11, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        _graph.Talking = talk.Over ? null : _document?.Find(talk.Part);
        _graph.InvalidateVisual();
    }

    private void Go(Action<Conversation> step)
    {
        if (_talk is { } talk && !Context.PlayMode.IsPlaying)
        {
            step(talk);
            ShowTalk();
        }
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
            Avalonia.Input.Key.Z when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Step(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y => () => Step(d => d.Redo()),
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    private void Fail(Exception ex, string action)
    {
        (_message.Text, _message.Foreground, _message.IsVisible) = (ex.Message, ShellTheme.Error, true);
        EditorLog.ActionFailed(Context.Logger, ex, action);
    }

    private static Button Small(string text, Action click)
    {
        var button = new Button { Content = new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => click();
        return button;
    }
}
