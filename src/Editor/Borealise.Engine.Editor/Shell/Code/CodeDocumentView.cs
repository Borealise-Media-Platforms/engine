// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scripting.Syntax;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>A problem in a script, at its 1-based line and column.</summary>
internal sealed record CodeProblem(int Line, int Column, bool IsError, string Message);

/// <summary>
/// One open script in the Script Editor: the text (highlighted by its extension, with line numbers), a status line
/// (cursor, saved or not, how it is checked) and its problems, which jump to their line when clicked. A mission script
/// is checked shortly after typing stops; a C# file shows the last build's errors for it and offers what can be written (<see cref="CompletionPopup"/>).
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
    private readonly Func<ScriptDocument, IEnumerable<CodeProblem>> _buildProblems;
    private IReadOnlyList<CodeProblem> _checked = [];

    public CodeDocumentView(ScriptDocument document, Func<ScriptDocument, IEnumerable<CodeProblem>> buildProblems, Func<IReadOnlyList<string>> otherScripts)
    {
        Document = document;
        _buildProblems = buildProblems;
        _editor.Text = document.Text;
        _editor.SyntaxHighlighting = DarkHighlighting.For(Highlighting(document.FullPath));
        _editor.TextArea.TextView.LinkTextForegroundBrush = ShellTheme.Accent;
        _problems.IsVisible = false;
        if (document.Kind == ScriptKind.CSharp)
        {
            _ = new CompletionPopup(_editor, otherScripts);
        }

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
        Children.AddRange([_problems, _status, _editor]);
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

    /// <summary>Shows the problems again: C# files get the newest build's.</summary>
    public void ShowProblems()
    {
        var problems = (Document.Kind == ScriptKind.CSharp ? _buildProblems(Document) : _checked).ToList();
        if (problems.Count == _problems.ItemCount && _problems.Items.OfType<ListBoxItem>().Select(i => i.Tag).SequenceEqual(problems))
        {
            return;
        }

        _problems.ItemsSource = problems.Select(p => new ListBoxItem
        {
            Tag = p,
            Content = new TextBlock { Text = string.Create(CultureInfo.InvariantCulture, $"{p.Line}:{p.Column}  {p.Message}"), FontFamily = ShellTheme.CodeFont, FontSize = 12, Foreground = p.IsError ? ShellTheme.Error : ShellTheme.Warning },
        }).ToList();
        _problems.IsVisible = problems.Count > 0;
        ShowStatus();
    }

    public bool GoTo(int line, int column)
    {
        var offset = _editor.Document.GetOffset(Math.Clamp(line, 1, _editor.Document.LineCount), Math.Max(1, column));
        _editor.CaretOffset = offset;
        _editor.TextArea.Caret.BringCaretToView();
        return _editor.TextArea.Focus();
    }

    private void Check()
    {
        if (Document.Kind == ScriptKind.Mission)
        {
            _checked = [.. Document.Check().Select(d => new CodeProblem(d.Location.Line, d.Location.Column, d.Severity == DiagnosticSeverity.Error, $"{d.Code}: {d.Message}"))];
        }

        ShowProblems();
    }

    private void ShowStatus()
    {
        var how = Document.Kind switch
        {
            ScriptKind.Mission => "checked as you type",
            ScriptKind.CSharp => "compiled and hot-reloaded when saved",
            _ => "text",
        };
        _status.Text = string.Create(CultureInfo.InvariantCulture, $"Ln {Line}, Col {Column}   {(Document.IsDirty ? "unsaved" : "saved")}   {how}   {Document.FullPath}");
    }
}
