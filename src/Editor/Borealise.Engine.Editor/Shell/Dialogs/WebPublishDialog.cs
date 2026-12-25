// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Net;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Build > Publish for the Browser: follows <see cref="WebPublisher"/> from what is missing to the finished ZIP. Closing the
/// window leaves the work running (the toolbar shows it); the menu entry brings it back.
/// </summary>
internal sealed class WebPublishDialog : ShellDialog
{
    private static readonly Uri NewGame = new("https://itch.io/game/new");

    private readonly EditorApp _editor;
    private readonly WebPublisher _web;
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly SelectableTextBlock _text = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, MinHeight = 4 };
    private readonly SelectableTextBlock _command = new() { FontFamily = ShellTheme.CodeFont, FontSize = 12, TextWrapping = TextWrapping.Wrap, Background = ShellTheme.ChromeDark, Padding = new Avalonia.Thickness(8) };
    private readonly StackPanel _howTo = new() { Spacing = 4 };
    private readonly WrapPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _problem = new() { Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private WebPublishState? _shown;

    public WebPublishDialog(EditorApp editor)
        : base("Publish for the Browser", 560)
    {
        (_editor, _web) = (editor, editor.ShellBuild.Web);
        _howTo.Children.AddRange([
            new TextBlock { Text = "Put it on itch.io", FontWeight = FontWeight.SemiBold, Margin = new Avalonia.Thickness(0, 6, 0, 0) },
            Step("1. Create a new project there. For \"Kind of project\" choose HTML."),
            Step("2. Upload the ZIP and tick \"This file will be played in the browser\"."),
            Step("3. Under \"Embed options\" set 1280 x 720 and tick the fullscreen button."),
            Step("4. Save, open the page and send the link."),
            Note("Any other web space works too: unpack the ZIP there. The address has to begin with https."),
        ]);
        Content = Body(_title, _text, _command, _progress, _howTo, _problem, _buttons);
        _timer.Tick += (_, _) => ShowState();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
        ShowState();
    }

    private static TextBlock Step(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private void ShowState()
    {
        var state = _web.State;
        var other = !_web.IsWorking && _editor.ShellBuild.IsBusy; // the other builds use the same folders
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
        if (sameStep && _web.IsWorking)
        {
            return; // another line of the same work: the buttons under the mouse stay
        }

        (_title.Text, var answers) = state.Step switch
        {
            WebPublishStep.Looking => ("Looking what is needed", Working()),
            WebPublishStep.NeedsTools => ("One thing is missing", [("Install and Go On", _web.InstallAndGoOn), ("Not Now", Close)]),
            WebPublishStep.Installing => ("Installing the browser tools", Working()),
            WebPublishStep.Building => ("Building", Working()),
            WebPublishStep.Packing => ("Packing", Working()),
            WebPublishStep.Done => ("Your game is ready for the browser", [("Try It", TryIt), ("Show the ZIP", () => _editor.ShellShowInFiles(_web.Zip)), ("Open itch.io", () => Browse(NewGame)), ("Close", Close)]),
            WebPublishStep.Impossible => ("Not in the browser yet", [("Close", Close)]),
            WebPublishStep.Failed => (state.Command is null ? "That did not work" : "One thing is missing", state.Command is { } command
                ? [("Copy the Command", () => _ = Clipboard?.SetTextAsync(command)), ("Try Again", Again), ("Close", Close)]
                : [("Try Again", Again), ("Close", Close)]),
            _ => ("Publish for the Browser", (IReadOnlyList<(string, Action)>)[("Start", Again), ("Close", Close)]),
        };
        if (!_web.IsWorking)
        {
            _web.Seen();
        }

        (_command.Text, _command.IsVisible) = (state.Command, state.Command is not null);
        _progress.IsVisible = _web.IsWorking;
        _howTo.IsVisible = state.Step == WebPublishStep.Done;
        _problem.IsVisible = false;
        if (state.Step == WebPublishStep.Done)
        {
            _text.Text = $"{_web.Zip}\n{state.Text}";
        }

        _buttons.Children.Clear();
        foreach (var (text, run) in answers)
        {
            var button = new Button { Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Avalonia.Thickness(8, 0, 0, 0) };
            button.Click += (_, _) => run();
            _buttons.Children.Add(button);
        }
    }

    private IReadOnlyList<(string, Action)> Working() => [("Stop", _web.Cancel), ("Go On in the Background", Close)];

    private void Again() => _editor.ShellPublishForTheBrowser();

    private void TryIt()
    {
        try
        {
            Browse(_web.Try());
        }
        catch (HttpListenerException ex)
        {
            Say($"The game could not be served on this computer: {ex.Message}");
        }
    }

    private void Browse(Uri address)
    {
        if (!Application.OpenUrl(address))
        {
            Say($"No browser could be started. Open this address yourself: {address}");
        }
    }

    private void Say(string problem) => (_problem.Text, _problem.IsVisible) = (problem, true);
}
