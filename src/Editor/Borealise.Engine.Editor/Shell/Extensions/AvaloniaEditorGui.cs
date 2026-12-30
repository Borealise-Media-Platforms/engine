// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Extensions;

namespace Borealise.Engine.Editor.Shell.Extensions;

/// <summary>
/// The extensions' immediate-mode GUI drawn with Avalonia controls. Each pass (<see cref="Begin"/>, the extension's
/// calls, <see cref="End"/>) is matched against the previous one by order, kind and label: a widget that matches keeps
/// its control, so focus and typing survive; the rows are laid out again only when the sequence changed. What the user
/// did between passes (a click, typed text, a toggle) is what the next pass returns. <see cref="Interacted"/> asks the
/// host for that pass at once.
/// </summary>
internal sealed class AvaloniaEditorGui : IEditorGui
{
    private readonly StackPanel _root = new() { Spacing = 2, Margin = new Thickness(6) };
    private readonly List<GuiWidget> _widgets = [];
    private readonly List<bool> _sameLine = [];
    private string? _layout;
    private int _index;
    private bool _nextSameLine;

    /// <summary>The panel the widgets are laid out in.</summary>
    public Control View => _root;

    /// <summary>Raised when the user acts on a widget: the host runs the next pass without waiting.</summary>
    public event Action? Interacted;

    public void Begin() => (_index, _nextSameLine) = (0, false);

    public void End()
    {
        if (_index < _widgets.Count)
        {
            _widgets.RemoveRange(_index, _widgets.Count - _index);
            _sameLine.RemoveRange(_index, _sameLine.Count - _index);
        }

        var layout = string.Join("|", _widgets.Select((w, i) => (_sameLine[i] ? "+" : "") + w.Key));
        if (layout != _layout)
        {
            _layout = layout;
            Layout();
        }
    }

    public void Heading(string text) => Use(GuiWidget.Kind.Heading, text).ShowText(text);

    public void Text(string text) => Use(GuiWidget.Kind.Text, text).ShowText(text);

    public void Muted(string text) => Use(GuiWidget.Kind.Muted, text).ShowText(text);

    public void ErrorText(string text) => Use(GuiWidget.Kind.Error, text).ShowText(text);

    public void SuccessText(string text) => Use(GuiWidget.Kind.Success, text).ShowText(text);

    public void Paragraph(string text) => Use(GuiWidget.Kind.Paragraph, text).ShowText(text);

    public bool Button(string label, bool enabled = true) => Use(GuiWidget.Kind.Button, label).Button(enabled);

    public bool TextField(string label, ref string value, bool password = false, int maxLength = 256) =>
        Use(GuiWidget.Kind.TextField, label).TextField(ref value, password, maxLength);

    public bool Checkbox(string label, ref bool value) => Use(GuiWidget.Kind.Checkbox, label).Checkbox(ref value);

    public bool Selectable(string label, bool selected) => Use(GuiWidget.Kind.Selectable, label).Selectable(selected);

    public bool Section(string label, bool openByDefault = true) => Use(GuiWidget.Kind.Section, label).Section(openByDefault);

    public void SameLine() => _nextSameLine = _index > 0;

    public void Separator() => Use(GuiWidget.Kind.Separator, "");

    public void Space() => Use(GuiWidget.Kind.Space, "");

    public void Progress(float fraction, string? caption = null) => Use(GuiWidget.Kind.Progress, "").Progress(fraction, caption);

    /// <summary>
    /// The widget at this place in the pass: the previous pass's when it is the same kind and label. A line that came or went above it does not
    /// matter: a field somebody types in stays the same field.
    /// </summary>
    private GuiWidget Use(GuiWidget.Kind kind, string label)
    {
        // Text widgets match by kind alone: their text changes from pass to pass (counters, statuses).
        var key = GuiWidget.KeyOf(kind, label);
        if (_index == _widgets.Count || _widgets[_index].Key != key)
        {
            var found = GuiWidget.HasLabel(kind) ? _widgets.FindIndex(_index, w => w.Key == key) : -1;
            if (found >= 0)
            {
                _widgets.RemoveRange(_index, found - _index);
                _sameLine.RemoveRange(_index, found - _index);
            }
            else
            {
                _widgets.Insert(_index, new GuiWidget(kind, label, () => Interacted?.Invoke()));
                _sameLine.Insert(_index, false);
            }
        }

        _sameLine[_index] = _nextSameLine;
        _nextSameLine = false;
        return _widgets[_index++];
    }

    private void Layout()
    {
        var focused = _widgets.Select(w => w.Focusable).FirstOrDefault(c => c is { IsFocused: true });
        foreach (var row in _root.Children.OfType<Panel>())
        {
            row.Children.Clear();
        }

        _root.Children.Clear();
        StackPanel? current = null;
        for (var i = 0; i < _widgets.Count; i++)
        {
            if (current is null || !_sameLine[i])
            {
                current = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                _root.Children.Add(current);
            }

            current.Children.Add(_widgets[i].Control);
        }

        // A lone widget in its row takes the row's width (paragraphs wrap, progress bars and fields stretch).
        foreach (var row in _root.Children.OfType<StackPanel>().ToList())
        {
            if (row.Children.Count == 1)
            {
                var only = row.Children[0];
                row.Children.Clear();
                var cell = new DockPanel();
                cell.Children.Add(only);
                _root.Children[_root.Children.IndexOf(row)] = cell;
            }
        }

        focused?.Focus(); // taken out of the window and put back, it had lost it
    }
}
