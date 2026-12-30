// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Build > Run on a Phone: which phone, and how it goes there. Closing it stops nothing.</summary>
internal sealed class PhoneDialog : ShellDialog
{
    private readonly EditorApp _editor;
    private readonly AndroidRunner _phone;
    private readonly ComboBox _devices = new() { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "No phone is connected" };
    private readonly TextBlock _note = Note("");
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold };
    private readonly SelectableTextBlock _text = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private IReadOnlyList<AndroidDevice> _listed = [];
    private (PublishStep Step, bool Runs, bool Remove, bool Busy)? _shown;
    private int _ticks;

    public PhoneDialog(EditorApp editor)
        : base("Run on a Phone", 560)
    {
        (_editor, _phone) = (editor, editor.ShellBuild.Phone);
        var address = new TextBox { PlaceholderText = "192.168.1.20:37123", Width = 190 };
        var code = new TextBox { PlaceholderText = "code", Width = 80 };
        var wireless = new Expander
        {
            Header = "Without a cable",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = Body(
                Note("Android 11 and later, in the same Wi-Fi. On the phone: Settings > System > Developer options > Wireless debugging.\n1. The first time tap \"Pair device with pairing code\" there, write the address and the code it shows here, and Pair.\n2. Then write the address from the Wireless debugging screen itself, and Connect."),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { address, code, Button("Pair", () => _ = _phone.Pair(address.Text ?? "", code.Text ?? "")), Button("Connect", () => _ = _phone.Connect(address.Text ?? "")) },
                }),
        };
        _devices.SelectionChanged += (_, _) =>
        {
            if (_devices.SelectedIndex is >= 0 and var i && i < _listed.Count)
            {
                _phone.Choose(_listed[i]);
            }
        };
        Content = Body(_devices, _note, wireless, _title, _text, _progress, _buttons);
        _timer.Tick += (_, _) => ShowState();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
        ShowState();
    }

    private static Button Button(string text, Action run)
    {
        var button = new Button { Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => run();
        return button;
    }

    private void ShowState()
    {
        if (_ticks++ % 12 == 0 && !_phone.IsWorking)
        {
            _ = _phone.Look(); // every three seconds: a phone that is plugged in shows up by itself
        }

        var devices = _phone.Devices;
        if (!devices.SequenceEqual(_listed) && !_devices.IsDropDownOpen)
        {
            _listed = devices;
            _devices.ItemsSource = devices.Select(d => d.ToString()).ToList();
            _devices.SelectedIndex = devices.Count == 0 ? -1 : Math.Max(0, devices.ToList().FindIndex(d => d.Serial == _phone.Serial));
        }

        (_note.Text, _note.IsVisible) = (_phone.Note, _phone.Note is not null && !_phone.IsWorking);
        var state = _phone.State;
        _text.Text = state.Command is { } command ? $"{state.Text}\n{command}" : state.Text;
        _text.IsVisible = state.Text is { Length: > 0 };
        var busy = !_phone.IsWorking && _editor.ShellBuild.IsBusy;
        var now = (state.Step, _phone.RunsOn is not null, _phone.MayRemove, busy);
        if (_shown == now)
        {
            return;
        }

        _shown = now;
        if (!_phone.IsWorking)
        {
            _phone.Seen();
        }

        (_progress.IsVisible, _devices.IsEnabled) = (_phone.IsWorking, !_phone.IsWorking);
        (_title.Text, IReadOnlyList<(string, Action)> answers) = state.Step switch
        {
            PublishStep.NeedsTools => ("One thing is missing", [("I Agree, Install and Go On", _phone.InstallAndGoOn), ("Not Now", Close)]),
            PublishStep.Failed when _phone.MayRemove => ("The phone has this game already", [("Remove It with Its Saves", () => _editor.ShellRunOnPhone(remove: true)), ("Close", Close)]),
            PublishStep.Failed => ("That did not work", [("Try Again", Run), ("Close", Close)]),
            PublishStep.Done => ("It runs", [("Run Again", Run), ("Stop the Game", () => _ = _phone.StopGameAsync()), ("Close", Close)]),
            _ when _phone.IsWorking => (state.Step == PublishStep.Installing ? "Installing the tools" : "Getting the game there", [("Stop", _phone.Cancel), ("Go On in the Background", Close)]),
            _ => ("", (IReadOnlyList<(string, Action)>)[("Run", Run), ("Close", Close)]),
        };
        _title.IsVisible = _title.Text.Length > 0;
        _buttons.IsEnabled = !busy;
        _buttons.Children.Clear();
        foreach (var (text, run) in answers)
        {
            var button = Button(text, run);
            if (_buttons.Children.Count == 0 && !_phone.IsWorking && !_phone.MayRemove && state.Step != PublishStep.NeedsTools) // Enter agrees to nothing
            {
                button.IsDefault = true;
                button.Classes.Add("accent");
            }

            _buttons.Children.Add(button);
        }
    }

    private void Run() => _editor.ShellRunOnPhone(remove: false);
}
