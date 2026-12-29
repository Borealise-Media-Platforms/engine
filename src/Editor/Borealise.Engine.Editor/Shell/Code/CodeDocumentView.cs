// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scripting.Syntax;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>A problem in a script, at its 1-based line and column.</summary>
/// <param name="From">Where its letters begin, when that is known; else it is about the word at the column.</param>
internal sealed record CodeProblem(int Line, int Column, bool IsError, string Message, int? From = null, int Length = 0);

/// <summary>What the scripts' last build says about a file.</summary>
/// <param name="Busy">A build runs or is about to: what is here may be about an older text.</param>
/// <param name="Good">It went well, and every saved change is in it.</param>
/// <param name="Problems">Its errors and warnings in this file.</param>
internal sealed record ScriptBuild(bool Busy, bool Good, IReadOnlyList<CodeProblem> Problems);

/// <summary>
/// One open script in the Script Editor: the text (highlighted by its extension, with line numbers), a status line
/// (cursor, saved or not, how it is checked) and its problems, which jump to their line when clicked. A mission script
/// is checked shortly after typing stops, and so is a C# file (<see cref="CodeAnalysis"/>), which shows the last build's warnings as well and
/// offers what can be written (<see cref="CompletionPopup"/>). Ctrl+F finds, Ctrl+H replaces, Ctrl+G goes to a line, F12 or Ctrl+click to
/// where a name is declared.
/// </summary>
internal sealed class CodeDocumentView : DockPanel
{
    private readonly TextEditor _editor = new()
    {
        FontFamily = ShellTheme.CodeFont,
        Background = ShellTheme.ChromeDark,
        Foreground = ShellTheme.Text,
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
    };

    private readonly TextBlock _status = new() { FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(6, 3), TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly ListBox _problems = new() { MaxHeight = 130, Background = ShellTheme.Chrome };
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly Func<ScriptDocument, ScriptBuild> _build;
    private readonly Func<ScriptSurroundings> _around;
    private readonly CodeMarks _marks;
    private readonly FindBar _find;
    private IReadOnlyList<CodeProblem> _checked = [];
    private bool _live; // the C# file was looked at here; before that, and without an SDK, there is only the build
    private bool _looking, _lookAgain;
    private DateTime _savedAt;
    private string? _good; // the last text the build was content with
    private ScriptBuild? _lastBuild;

    public CodeDocumentView(ScriptDocument document, Func<ScriptDocument, ScriptBuild> build, Func<ScriptSurroundings> around)
    {
        Document = document;
        (_build, _around) = (build, around);
        _editor.Text = document.Text;
        _editor.SyntaxHighlighting = DarkHighlighting.For(Highlighting(document.FullPath));
        _editor.TextArea.TextView.LinkTextForegroundBrush = ShellTheme.Accent;
        _problems.IsVisible = false;
        _marks = new CodeMarks(_editor.Document, _editor.TextArea.TextView);
        _find = new FindBar(_editor, _marks);
        if (document.Kind == ScriptKind.CSharp)
        {
            _ = new CompletionPopup(_editor, around);
            _editor.TextArea.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (e.KeyModifiers == KeyModifiers.Control && e.GetCurrentPoint(_editor).Properties.IsLeftButtonPressed && _editor.GetPositionFromPoint(e.GetPosition(_editor)) is { } at)
                {
                    e.Handled = true;
                    _editor.TextArea.Focus(); // the press is taken from it, and the next keys must not go to the scene
                    _editor.CaretOffset = _editor.Document.GetOffset(at.Location);
                    GoToSource();
                }
            }, RoutingStrategies.Tunnel);
        }

        _editor.PointerHover += (_, e) =>
        {
            if (_editor.GetPositionFromPoint(e.GetPosition(_editor)) is { } at && _marks.At(_editor.Document.GetOffset(at.Location)) is { Length: > 0 } problem)
            {
                ToolTip.SetTip(_editor, new TextBlock { Text = problem, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 520 });
                ToolTip.SetIsOpen(_editor, true);
            }
        };
        _editor.PointerHoverStopped += (_, _) =>
        {
            ToolTip.SetIsOpen(_editor, false);
            ToolTip.SetTip(_editor, null);
        };
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);

        _editor.TextChanged += (_, _) =>
        {
            document.Text = _editor.Text.ReplaceLineEndings("\n");
            _check.Stop();
            _check.Start(); // checked once typing stops
            Changed?.Invoke();
            ShowStatus();
        };
        _editor.TextArea.Caret.PositionChanged += (_, _) => ShowStatus();
        _check.Tick += (_, _) =>
        {
            _check.Stop();
            Check();
        };
        _problems.Styles.Add(ShellTheme.CompactItems());
        _problems.SelectionChanged += (_, _) =>
        {
            if (_problems.SelectedItem is ListBoxItem { Tag: CodeProblem problem })
            {
                GoTo(problem.Line, problem.Column);
            }
        };
        SetDock(_problems, Avalonia.Controls.Dock.Bottom);
        SetDock(_status, Avalonia.Controls.Dock.Bottom);
        SetDock(_find, Avalonia.Controls.Dock.Top);
        Children.AddRange([_find, _problems, _status, _editor]);
        Check();
        ShowStatus();
    }

    public ScriptDocument Document { get; }

    /// <summary>Looks and writes as the preferences say.</summary>
    public void Take(CodePreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        (_editor.FontSize, _editor.ShowLineNumbers, _editor.WordWrap) = (preferences.FontSize, preferences.LineNumbers, preferences.WrapLines);
        (_editor.Options.IndentationSize, _editor.Options.ConvertTabsToSpaces, _editor.Options.HighlightCurrentLine) = (preferences.TabSize, !preferences.KeepTabs, preferences.HighlightLine);
    }

    /// <summary>The text changed (the tab's unsaved mark follows).</summary>
    public event Action? Changed;

    /// <summary>F12 found where a name is declared: in this file or another of the project.</summary>
    public event Action<CodeSource>? SourceFound;

    public int Offset => _editor.CaretOffset;

    public int Line => _editor.TextArea.Caret.Line;

    public int Column => _editor.TextArea.Caret.Column;

    /// <summary>The highlighting for a file, by its extension; mission scripts read close enough to JavaScript.</summary>
    public static IHighlightingDefinition? Highlighting(string path) =>
        Path.GetExtension(path).Equals(".brlss", StringComparison.OrdinalIgnoreCase)
            ? HighlightingManager.Instance.GetDefinition("JavaScript")
            : HighlightingManager.Instance.GetDefinitionByExtension(Path.GetExtension(path));

    public void Save()
    {
        Document.Save();
        _savedAt = DateTime.UtcNow;
        ShowStatus();
    }

    /// <summary>Takes the file's text from disk after it changed there (no unsaved edits here).</summary>
    public void Reload()
    {
        if (_editor.Text != Document.Text)
        {
            _editor.Text = Document.Text;
        }
    }

    /// <summary>Shows the problems again: those found here, and for a saved C# file the newest build's.</summary>
    public void ShowProblems()
    {
        if (Document.Kind == ScriptKind.CSharp)
        {
            FollowBuild();
        }

        var problems = (Document.Kind == ScriptKind.CSharp && _lastBuild is { } build ? WithBuild(_checked, build.Problems, _live, Document.IsDirty || build.Busy || JustSaved) : _checked).ToList();
        if (problems.Count == _problems.ItemCount && _problems.Items.OfType<ListBoxItem>().Select(i => i.Tag).SequenceEqual(problems))
        {
            return;
        }

        _marks.Show(problems);
        _problems.ItemsSource = problems.Select(p => new ListBoxItem
        {
            Tag = p,
            Content = new TextBlock { Text = string.Create(CultureInfo.InvariantCulture, $"{p.Line}:{p.Column}  {p.Message}"), FontFamily = ShellTheme.CodeFont, FontSize = 12, Foreground = p.IsError ? ShellTheme.Error : ShellTheme.Warning },
        }).ToList();
        _problems.IsVisible = problems.Count > 0;
        ShowStatus();
    }

    /// <summary>The build notices a saved file within a second or so; until then what it says is about the text before.</summary>
    private bool JustSaved => DateTime.UtcNow - _savedAt < TimeSpan.FromSeconds(3);

    /// <summary>What is found while typing together with the build's: that knows the warnings, but its lines are only right for the saved text.</summary>
    /// <param name="live">Whether the file was looked at while typing at all.</param>
    /// <param name="old">The build's are about another text than the one shown.</param>
    public static IEnumerable<CodeProblem> WithBuild(IReadOnlyList<CodeProblem> found, IReadOnlyList<CodeProblem> build, bool live, bool old)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(build);
        return !live ? build : old ? found : found.Concat(build.Where(b => !found.Any(f => f.Line == b.Line && f.Message == b.Message))).OrderBy(p => p.Line).ThenBy(p => p.Column);
    }

    /// <summary>Another build came: the other files may have changed with it, and this text may be known to be right.</summary>
    private void FollowBuild()
    {
        var build = _build(Document);
        var news = _lastBuild is null || build.Busy != _lastBuild.Busy || build.Good != _lastBuild.Good || !build.Problems.SequenceEqual(_lastBuild.Problems);
        _lastBuild = build;
        if (build.Good && !JustSaved && !Document.IsDirty && _good != Document.SavedText)
        {
            (_good, news) = (Document.SavedText, true);
        }

        if (news && !build.Busy)
        {
            _check.Stop();
            _check.Start();
        }
    }

    public bool GoTo(int line, int column) => GoTo(_editor.Document.GetOffset(Math.Clamp(line, 1, _editor.Document.LineCount), Math.Max(1, column)));

    public bool GoTo(int offset)
    {
        _editor.CaretOffset = Math.Clamp(offset, 0, _editor.Document.TextLength);
        _editor.TextArea.Caret.BringCaretToView();
        return _editor.TextArea.Focus();
    }

    private void Check()
    {
        if (Document.Kind == ScriptKind.Mission)
        {
            _checked = [.. Document.Check().Select(d => new CodeProblem(d.Location.Line, d.Location.Column, d.Severity == DiagnosticSeverity.Error, $"{d.Code}: {d.Message}"))];
        }
        else if (Document.Kind == ScriptKind.CSharp)
        {
            LookOver();
        }

        ShowProblems();
    }

    /// <summary>Finds the errors of the C# text as it stands, beside the editor's frames. One look at a time: typing on asks for another after it.</summary>
    private async void LookOver()
    {
        if (_looking)
        {
            _lookAgain = true;
            return;
        }

        _looking = true;
        var (text, good, around) = (_editor.Document.Text, _good, _around());
        try
        {
            var errors = await Task.Run(() => SdkCompiler.IsAvailable ? Errors(text, good, Document.FullPath, around) : null).ConfigureAwait(true);
            if (errors is not null && text == _editor.Document.Text)
            {
                (_live, _checked) = (true, [.. errors.Select(e => new CodeProblem(e.Line, e.Column, true, $"{e.Code}: {e.Message}", e.From, e.Length))]);
                ShowProblems();
            }
        }
        catch (Exception ex) when (IsNoCompiler(ex))
        {
            // the build still says what is wrong
        }
        finally
        {
            _looking = false;
        }

        if (_lookAgain)
        {
            _lookAgain = false;
            LookOver();
        }
    }

    /// <summary>A script file just being written, or an SDK whose compiler is not like the one this was built with: the editor goes on without.</summary>
    private static bool IsNoCompiler(Exception ex) => ex is IOException or UnauthorizedAccessException or BadImageFormatException or TypeLoadException or MissingMemberException;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] // compiled after the compiler was found
    private static IReadOnlyList<CodeError> Errors(string text, string? good, string path, ScriptSurroundings around)
    {
        var (others, references) = (around.Others(), around.References());
        var errors = CodeAnalysis.Errors(text, path, others, references);
        return errors.Count == 0 || good is null ? errors : CodeAnalysis.Without(errors, CodeAnalysis.Errors(good, path, others, references));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static CodeSource? Declaration(string text, int at, string path, ScriptSurroundings around) => CodeAnalysis.Declaration(text, at, path, around.Others(), around.References());

    /// <summary>Goes to where the name at the cursor is declared, or says why it cannot.</summary>
    private async void GoToSource()
    {
        var (text, at, around) = (_editor.Document.Text, _editor.CaretOffset, _around());
        CodeSource? source;
        try
        {
            if (!await Task.Run(() => SdkCompiler.IsAvailable).ConfigureAwait(true))
            {
                _status.Text = "Going to a declaration needs the .NET SDK";
                return;
            }

            source = await Task.Run(() => Declaration(text, at, Document.FullPath, around)).ConfigureAwait(true);
        }
        catch (Exception ex) when (IsNoCompiler(ex))
        {
            _status.Text = "This cannot be looked up now";
            return;
        }

        if (source is { File.Length: > 0 })
        {
            SourceFound?.Invoke(source);
        }
        else
        {
            _status.Text = source is null ? "There is no name here that is known" : source.Assembly.Length > 0 ? $"{source.Name} is a part of {source.Assembly}: there is no script of the project to open" : $"{source.Name} has no script to open";
        }
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        Action? action = (e.Key, e.KeyModifiers) switch
        {
            (Avalonia.Input.Key.F, KeyModifiers.Control) => () => _find.Find(replace: false),
            (Avalonia.Input.Key.H, KeyModifiers.Control) => () => _find.Find(replace: true),
            (Avalonia.Input.Key.G, KeyModifiers.Control) => _find.AskLine,
            (Avalonia.Input.Key.F3, KeyModifiers.None) => () => _find.Step(backwards: false),
            (Avalonia.Input.Key.F3, KeyModifiers.Shift) => () => _find.Step(backwards: true),
            (Avalonia.Input.Key.F12, KeyModifiers.None) when Document.Kind == ScriptKind.CSharp => GoToSource,
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    private void ShowStatus()
    {
        var how = Document.Kind switch
        {
            ScriptKind.Mission => "checked as you type",
            ScriptKind.CSharp => "checked as you type, compiled and hot-reloaded when saved",
            _ => "text",
        };
        _status.Text = string.Create(CultureInfo.InvariantCulture, $"Ln {Line}, Col {Column}   {(Document.IsDirty ? "unsaved" : "saved")}   {how}   {Document.FullPath}");
    }
}
