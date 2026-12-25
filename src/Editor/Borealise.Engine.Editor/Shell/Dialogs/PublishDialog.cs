// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Follows a <see cref="GamePublisher"/> from what is missing to the finished file. Closing the window leaves the work running
/// (the toolbar shows it); the menu entry brings it back.
/// </summary>
internal abstract class PublishDialog : ShellDialog
{
    private readonly EditorApp _editor;
    private readonly GamePublisher _job;
    private readonly string _install, _done;
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly SelectableTextBlock _text = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, MinHeight = 4 };
    private readonly SelectableTextBlock _command = new() { FontFamily = ShellTheme.CodeFont, FontSize = 12, TextWrapping = TextWrapping.Wrap, Background = ShellTheme.ChromeDark, Padding = new Avalonia.Thickness(8) };
    private readonly StackPanel _howTo = new() { Spacing = 4 };
    private readonly WrapPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _problem = new() { Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private PublishState? _shown;

    /// <param name="install">The answer that installs what is missing.</param>
    /// <param name="done">The heading once the file is there.</param>
    /// <param name="howTo">What to do with the file: a heading, then steps.</param>
    protected PublishDialog(EditorApp editor, GamePublisher job, string title, string install, string done, params string[] howTo)
        : base(title, 560)
    {
        (_editor, _job, _install, _done) = (editor, job, install, done);
        _howTo.Children.Add(new TextBlock { Text = howTo[0], FontWeight = FontWeight.SemiBold, Margin = new Avalonia.Thickness(0, 6, 0, 0) });
        _howTo.Children.AddRange(howTo.Skip(1).Select(line => new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap }));
        Content = Body(_title, _text, _command, _progress, _howTo, _problem, _buttons);
        _timer.Tick += (_, _) => ShowState();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>What can be done with the finished file.</summary>
    protected abstract IReadOnlyList<(string, Action)> Finished();

    protected abstract void Again();

    protected void ShowFile() => _editor.ShellShowInFiles(_job.File);

    protected void Browse(Uri address)
    {
        if (!Application.OpenUrl(address))
        {
            Say($"No browser could be started. Open this address yourself: {address}");
        }
    }

    protected void Say(string problem) => (_problem.Text, _problem.IsVisible) = (problem, true);

    protected void ShowState()
    {
        var state = _job.State;
        var other = !_job.IsWorking && _editor.ShellBuild.IsBusy; // the other builds use the same folders
        if (state == _shown && _buttons.IsEnabled == !other)
        {
            return;
        }

        _buttons.IsEnabled = !other;
        if (state == _shown)
        {
            return;
        }

        var sameStep = _shown?.Step == state.Step;
        _shown = state;
        _text.Text = state.Text;
        if (sameStep && _job.IsWorking)
        {
            return; // another line of the same work: the buttons under the mouse stay
        }

        (_title.Text, var answers) = state.Step switch
        {
            PublishStep.Looking => ("Looking what is needed", Working()),
            PublishStep.NeedsTools => ("One thing is missing", [(_install, _job.InstallAndGoOn), ("Not Now", Close)]),
            PublishStep.Installing => ("Installing the tools", Working()),
            PublishStep.Building => ("Building", Working()),
            PublishStep.Packing => ("Packing", Working()),
            PublishStep.Done => (_done, [.. Finished(), ("Close", Close)]),
            PublishStep.Impossible => ("Not possible yet", [("Close", Close)]),
            PublishStep.Failed => (state.Command is null ? "That did not work" : "One thing is missing", state.Command is { } command
                ? [("Copy the Command", () => _ = Clipboard?.SetTextAsync(command)), ("Try Again", Again), ("Close", Close)]
                : [("Try Again", Again), ("Close", Close)]),
            _ => (Title!, (IReadOnlyList<(string, Action)>)[("Start", Again), ("Close", Close)]),
        };
        if (!_job.IsWorking)
        {
            _job.Seen();
        }

        (_command.Text, _command.IsVisible) = (state.Command, state.Command is not null);
        _progress.IsVisible = _job.IsWorking;
        _howTo.IsVisible = state.Step == PublishStep.Done;
        _problem.IsVisible = false;
        if (state.Step == PublishStep.Done)
        {
            _text.Text = $"{_job.File}\n{state.Text}";
        }

        _buttons.Children.Clear();
        foreach (var (text, run) in answers)
        {
            var button = new Button { Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Avalonia.Thickness(8, 0, 0, 0) };
            button.Click += (_, _) => run();
            _buttons.Children.Add(button);
        }
    }

    private IReadOnlyList<(string, Action)> Working() => [("Stop", _job.Cancel), ("Go On in the Background", Close)];
}
