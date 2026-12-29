// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using AvaloniaEdit;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>
/// The bar over a script for finding, replacing and going to a line. Enter finds the next one and Shift+Enter the one before; in the lower
/// field Enter replaces one. Esc closes it.
/// </summary>
internal sealed class FindBar : Border
{
    private readonly TextEditor _editor;
    private readonly CodeMarks _marks;
    private readonly TextBox _what = Field("Find"), _with = Field("Replace with"), _line = Field("Line");
    private readonly TextBlock _count = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0), MinWidth = 70 };
    private readonly ToggleButton _case, _word;
    private readonly StackPanel _find, _replace, _goTo;
    private IReadOnlyList<int> _found = [];
    private int _from; // where the search began: typing more letters looks again from there

    public FindBar(TextEditor editor, CodeMarks marks)
    {
        (_editor, _marks) = (editor, marks);
        (Background, BorderBrush, BorderThickness, Padding, IsVisible) = (ShellTheme.Chrome, ShellTheme.Line, new Thickness(0, 0, 0, 1), new Thickness(6, 3), false);
        _case = Option(Icons.CaseSensitive, "Match case (Alt+C)");
        _word = Option(Icons.WholeWord, "Whole words only (Alt+W)");
        _find = Row(_what, _case, _word, ShellTheme.IconButton(Icons.ArrowUp, "Previous (Shift+F3)", () => Step(backwards: true), 24), ShellTheme.IconButton(Icons.ArrowDown, "Next (F3)", () => Step(backwards: false), 24), _count, ShellTheme.IconButton(Icons.X, "Close (Esc)", Close, 24));
        _replace = Row(_with, ShellTheme.IconButton(Icons.Replace, "Replace this one (Enter)", ReplaceOne, 24), ShellTheme.IconButton(Icons.ReplaceAll, "Replace all (Ctrl+Enter)", ReplaceAll, 24));
        _goTo = Row(_line, ShellTheme.IconButton(Icons.X, "Close (Esc)", Close, 24));
        Child = new StackPanel { Spacing = 3, Children = { _find, _replace, _goTo } };
        _what.TextChanged += (_, _) => LookAgain();
        editor.TextChanged += (_, _) =>
        {
            if (Finds)
            {
                Look();
            }
        };
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
    }

    private bool Finds => IsVisible && _find.IsVisible;

    private TextQuery Query => new(_what.Text ?? "", _case.IsChecked == true, _word.IsChecked == true);

    /// <summary>Opens for finding, or for finding and replacing, with what is selected in the text.</summary>
    public void Find(bool replace)
    {
        (IsVisible, _find.IsVisible, _replace.IsVisible, _goTo.IsVisible) = (true, true, replace, false);
        _from = _editor.SelectionStart;
        if (_editor.SelectedText is { Length: > 0 } selected && !selected.Contains('\n', StringComparison.Ordinal))
        {
            _what.Text = selected;
        }

        Look();
        Take(_what);
    }

    /// <summary>Opens for the number of a line.</summary>
    public void AskLine()
    {
        (IsVisible, _find.IsVisible, _replace.IsVisible, _goTo.IsVisible) = (true, false, false, true);
        _marks.Matches = ([], 0);
        _line.PlaceholderText = $"Line, 1 to {_editor.Document.LineCount}";
        _line.Text = "";
        Take(_line);
    }

    /// <summary>Goes to the next match or the one before, also while the bar is closed.</summary>
    public void Step(bool backwards)
    {
        if (!IsVisible)
        {
            _found = Query.In(_editor.Document.Text);
        }

        Select(TextQuery.Next(_found, backwards ? _editor.SelectionStart : _editor.SelectionStart + _editor.SelectionLength, backwards));
    }

    public void Close()
    {
        IsVisible = false;
        _marks.Matches = ([], 0);
        _editor.TextArea.Focus();
    }

    private void LookAgain()
    {
        Look();
        Select(TextQuery.Next(_found, _from, backwards: false));
    }

    /// <summary>Finds everything again: the text or what is searched for changed.</summary>
    private void Look()
    {
        _found = Query.In(_editor.Document.Text);
        _marks.Matches = (_found, Query.What.Length);
        Tell(-1);
    }

    private void Select(int match)
    {
        if (match >= 0)
        {
            var at = _found[match];
            _editor.Select(at, Query.What.Length);
            var place = _editor.Document.GetLocation(at);
            _editor.ScrollTo(place.Line, place.Column);
            if (!_what.IsFocused)
            {
                _from = at; // typing goes on from where it stepped to
            }
        }

        Tell(match);
    }

    private void Tell(int match) => _count.Text = Query.What.Length == 0 ? "" : _found.Count == 0 ? "Not found" : match < 0 ? $"{_found.Count} found" : $"{match + 1} of {_found.Count}";

    private void ReplaceOne()
    {
        if (_editor.SelectionLength == Query.What.Length && _found.Contains(_editor.SelectionStart))
        {
            var (at, with) = (_editor.SelectionStart, _with.Text ?? "");
            _editor.Document.Replace(at, _editor.SelectionLength, with);
            _editor.Select(at + with.Length, 0); // what was written is not searched again
        }

        Step(backwards: false);
    }

    private void ReplaceAll()
    {
        var (found, length, with) = (_found, Query.What.Length, _with.Text ?? "");
        if (found.Count == 0)
        {
            return;
        }

        using (_editor.Document.RunUpdate()) // one step to undo
        {
            foreach (var at in found.Reverse())
            {
                _editor.Document.Replace(at, length, with);
            }
        }

        _count.Text = $"{found.Count} replaced";
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        Action? action = e.Key switch
        {
            Avalonia.Input.Key.Escape => Close,
            Avalonia.Input.Key.Enter when _line.IsFocused => GoToLine,
            Avalonia.Input.Key.Enter when _with.IsFocused && e.KeyModifiers.HasFlag(KeyModifiers.Control) => ReplaceAll,
            Avalonia.Input.Key.Enter when _with.IsFocused => ReplaceOne,
            Avalonia.Input.Key.Enter => () => Step(e.KeyModifiers.HasFlag(KeyModifiers.Shift)),
            Avalonia.Input.Key.C when e.KeyModifiers == KeyModifiers.Alt => () => Turn(_case),
            Avalonia.Input.Key.W when e.KeyModifiers == KeyModifiers.Alt => () => Turn(_word),
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    private void Turn(ToggleButton option)
    {
        option.IsChecked = option.IsChecked != true;
        LookAgain();
    }

    private void GoToLine()
    {
        if (Sums.Read(_line.Text) is { } typed)
        {
            var line = (int)Math.Clamp(Math.Round(typed), 1, _editor.Document.LineCount);
            _editor.CaretOffset = _editor.Document.GetLineByNumber(line).Offset;
            _editor.ScrollTo(line, 1);
        }

        Close();
    }

    private ToggleButton Option(string icon, string tip)
    {
        var button = ShellTheme.IconButton(new ToggleButton(), icon, tip, 24);
        button.Click += (_, _) => LookAgain();
        return button;
    }

    private static void Take(TextBox field)
    {
        // Shown just now: it can have the keyboard only after it was laid out.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            field.Focus();
            field.SelectAll();
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        row.Children.AddRange(controls);
        return row;
    }

    private static TextBox Field(string words) => new() { PlaceholderText = words, Width = 260, FontSize = 12, MinHeight = 24, Padding = new Thickness(5, 2), VerticalContentAlignment = VerticalAlignment.Center, FontFamily = ShellTheme.CodeFont };
}
