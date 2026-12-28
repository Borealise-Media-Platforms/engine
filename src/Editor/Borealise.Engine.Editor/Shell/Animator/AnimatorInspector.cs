// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Animator;

/// <summary>The selected state (name, clip, speed, loop, default, its transitions) or transition (fade, exit time, conditions).</summary>
internal sealed class AnimatorInspector(AnimatorSelection selection, Func<IReadOnlyList<AnimatorClip>> clips, Func<bool> sprites, Action edited) : StackPanel
{
    private readonly List<Action> _refreshes = [];
    private object? _shown;

    public void Show(AnimatorControllerDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        object key = (selection.State, selection.Any, selection.Transition, selection.Transition?.Conditions.Count, selection.Transition?.ExitTime is null,
            string.Join("|", document.Parameters.Select(p => p.Name)), selection.State?.Name == document.DefaultState, clips().Count, sprites());
        if (!Equals(key, _shown))
        {
            _shown = key;
            Build(document);
        }

        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build(AnimatorControllerDocument document)
    {
        Children.Clear();
        _refreshes.Clear();
        Margin = new Thickness(6);
        if (selection.State is { } state && document.States.Contains(state))
        {
            State(document, state);
        }
        else if (selection.Transition is { } transition && document.Transitions.Contains(transition))
        {
            Transition(document, transition);
        }
        else
        {
            Children.Add(Note(selection.Any
                ? "Any State: its transitions fire from every state (they need a condition). Right-click it: Make Transition."
                : "Select a state or a transition. Right-click the graph to add a state; right-click a state to make a transition."));
        }
    }

    private void State(AnimatorControllerDocument document, AnimatorGraphState state)
    {
        Children.Add(Heading("State"));
        Put(PropertyEditors.Text("Name", () => state.Name, v => Edit(() => document.RenameState(state, v))));
        Put(clips() is { Count: > 0 } list
            ? PropertyEditors.Choice("Clip", [.. list.Select(c => c.Label)], () => list.FirstOrDefault(c => c.Value == state.Clip).Label ?? state.Clip, v => Edit(() => state.Clip = list.First(c => c.Label == v).Value))
            : PropertyEditors.Text("Clip", () => state.Clip, v => Edit(() => state.Clip = v)));
        Put(PropertyEditors.Number("Speed", () => state.Speed, v => Edit(() => state.Speed = (float)Math.Clamp(v, -10, 10)), 0.05));
        Put(PropertyEditors.Switch("Loop", () => state.Loop, v => Edit(() => state.Loop = v)));
        if (sprites())
        {
            Children.Add(Note("A clip that plays once stops at its end in a looping state too. Without Loop every clip does."));
        }

        var isDefault = state.Name == document.DefaultState;
        var setDefault = Button(isDefault ? "Default state" : "Set as default", () => Edit(() => document.DefaultState = state.Name));
        setDefault.IsEnabled = !isDefault;
        Children.Add(setDefault);
        Children.Add(Note("Transitions from this state:"));
        foreach (var t in document.Transitions.Where(t => t.From == state.Name))
        {
            Children.Add(Button($"-> {t.To}", () => selection.Select(null, false, t)));
        }
    }

    private void Transition(AnimatorControllerDocument document, AnimatorGraphTransition transition)
    {
        Children.Add(Heading($"{transition.From ?? "Any State"} -> {transition.To}"));
        if (!sprites()) // pictures change at once
        {
            Put(PropertyEditors.Number("Fade (s)", () => transition.Duration, v => Edit(() => transition.Duration = (float)Math.Clamp(v, 0, 10)), 0.01));
        }

        Put(PropertyEditors.Switch("Has exit time", () => transition.ExitTime is not null, v => Edit(() => transition.ExitTime = v ? 1f : null)));
        if (transition.ExitTime is not null)
        {
            Put(PropertyEditors.Number("Exit time", () => transition.ExitTime ?? 0, v => Edit(() => transition.ExitTime = (float)Math.Max(0, v)), 0.01));
            Children.Add(Note("In clip lengths: 1 is the end of the state's first cycle."));
        }

        Children.Add(Heading("Conditions (all must hold)"));
        foreach (var condition in transition.Conditions.ToList())
        {
            Children.Add(Condition(document, transition, condition));
        }

        Children.Add(Button("+ Condition", () => Edit(() => document.AddCondition(transition))));
        Children.Add(Button("Delete transition", () =>
        {
            document.Transitions.Remove(transition);
            selection.Select(null, false, null);
            edited();
        }));
    }

    private StackPanel Condition(AnimatorControllerDocument document, AnimatorGraphTransition transition, AnimatorGraphCondition condition)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
        var type = document.Parameters.Find(p => p.Name == condition.Parameter)?.Type ?? AnimatorParameterType.Float;
        panel.Children.Add(Add(PropertyEditors.Choice("Parameter", [.. document.Parameters.Select(p => p.Name)], () => condition.Parameter, v => Edit(() =>
        {
            condition.Parameter = v;
            var chosen = document.Parameters.Find(p => p.Name == v)!.Type;
            if (!AnimatorControllerDocument.ModesFor(chosen).Contains(condition.Mode))
            {
                condition.Mode = AnimatorControllerDocument.DefaultMode(chosen);
            }

            _shown = null; // the modes and threshold follow the parameter's type
        }))));
        var modes = AnimatorControllerDocument.ModesFor(type);
        if (modes.Count > 1)
        {
            panel.Children.Add(Add(PropertyEditors.Choice("Mode", [.. modes.Select(ModeLabel)], () => ModeLabel(condition.Mode), v => Edit(() => condition.Mode = modes.First(m => ModeLabel(m) == v)))));
        }

        if (type is AnimatorParameterType.Float or AnimatorParameterType.Int)
        {
            panel.Children.Add(Add(PropertyEditors.Number("Threshold", () => condition.Threshold, v => Edit(() => condition.Threshold = (float)v), 0.05)));
        }

        panel.Children.Add(Button("Remove condition", () => Edit(() => transition.Conditions.Remove(condition))));
        return panel;
    }

    public static string ModeLabel(AnimatorConditionMode mode) => mode switch
    {
        AnimatorConditionMode.Greater => ">",
        AnimatorConditionMode.Less => "<",
        AnimatorConditionMode.Equals => "==",
        AnimatorConditionMode.NotEquals => "!=",
        AnimatorConditionMode.IsTrue => "true",
        _ => "false",
    };

    private PropertyRow Add(PropertyRow row)
    {
        _refreshes.Add(row.Refresh);
        row.Refresh();
        return row;
    }

    private void Put(PropertyRow row) => Children.Add(Add(row));

    private void Edit(Action change)
    {
        change();
        edited();
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 4) };

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => click();
        return button;
    }
}
