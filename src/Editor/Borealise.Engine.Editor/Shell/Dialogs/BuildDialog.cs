// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;
using static Borealise.Engine.Editor.Shell.Dialogs.SettingsRows;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Build > Build Settings, as the ImGui window had it: the profile, the scripting backend and obfuscation for this
/// session, what the profile builds and where, Build, Build and Run, Validate Open Folder and Publish for the Browser, and the build's state
/// (refreshed while the window is open; the progress is in the Console).
/// </summary>
internal sealed class BuildDialog : ShellDialog
{
    private static readonly string[] Schemes = ["Letters (short ASCII)", "Unicode (accented-I glyphs)"];
    private readonly EditorApp _editor;
    private readonly StackPanel _settings = new() { Spacing = 6 };
    private readonly TextBlock _summary = Note("");
    private readonly TextBlock _state = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public BuildDialog(EditorApp editor)
        : base("Build Settings", 600)
    {
        _editor = editor;
        _buttons.Children.AddRange([
            Button("Build", () => editor.ShellStartBuild(run: false)),
            Button("Build and Run", () => editor.ShellStartBuild(run: true)),
            Button("Validate", editor.ShellValidateBuild),
        ]);
        var folder = Button("Open Folder", () => editor.ShellOpenFolder(editor.ShellBuild.OutputDirectory));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.AddRange([_buttons, folder]);
        Fill();
        var browser = Button("Publish for the Browser...", editor.ShellPublishForTheBrowser);
        ToolTip.SetTip(browser, "One ZIP for itch.io or any web space, whatever the profile above says. 2D games only.");
        Content = Body(_settings, _summary, Note("Profiles are defined in the project file (\"buildProfiles\"); see docs/build-system/building.md."), row, browser, _state);
        _timer.Tick += (_, _) => ShowState();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
        ShowState();
    }

    private void Fill()
    {
        var build = _editor.ShellBuild;
        var profiles = _editor.ShellBuildProfiles;
        var names = profiles.Select(p => p.Name).ToArray();
        var profile = profiles[Math.Max(0, Array.IndexOf(names, build.Profile))];
        string[] backends = [$"Profile default ({profile.ScriptingBackend.ToUpperInvariant()})", "JIT (CoreCLR, IL assemblies)", "AOT (NativeAOT, one native executable)"];
        var backend = Combo("Scripting backend", backends, build.ScriptingBackend switch { "jit" => 1, "aot" => 2, _ => 0 }, i => build.ScriptingBackend = i switch { 1 => "jit", 2 => "aot", _ => null });
        ToolTip.SetTip(backend, "JIT: IL on a private .NET runtime (about 80 MB). AOT: NativeAOT, no runtime (about 25 MB), needs the MSVC linker and takes about a minute longer. For this editor session; the project file is not changed.");
        var scheme = Combo("Names", Schemes, build.ObfuscationScheme == "unicode" ? 1 : 0, i => build.ObfuscationScheme = i == 1 ? "unicode" : "letters");
        scheme.IsVisible = build.Obfuscate;
        var obfuscate = Check("Obfuscate code", build.Obfuscate, v =>
        {
            build.Obfuscate = v;
            scheme.IsVisible = v;
        });
        ToolTip.SetTip(obfuscate, "Renames the game's classes, methods and fields and encrypts its string literals (JIT and AOT). The reverse map stays in the build folder; keep it private.");
        _settings.Children.Clear();
        _settings.Children.AddRange([
            Combo("Profile", names, Array.IndexOf(names, profile.Name), i =>
            {
                build.Profile = names[i];
                Dispatcher.UIThread.Post(Fill); // the backend's default and the summary follow the profile
            }),
            backend, obfuscate, scheme,
        ]);
        _summary.Text = $"{profile.Configuration}, {profile.Target}, {build.EffectiveScriptingBackend.ToUpperInvariant()}, console window: {(profile.ShowsConsole ? "yes" : "no")}\nOutput: {build.OutputDirectory}";
    }

    private void ShowState()
    {
        var build = _editor.ShellBuild;
        _buttons.IsEnabled = !build.IsBusy;
        if (build.Status is { } status)
        {
            (_state.Text, _state.Foreground) = (status + " - progress in the Console", ShellTheme.Warning);
        }
        else if (build.LastBuild is { } last)
        {
            var errors = last.Diagnostics.Count(d => d.Severity == Borealise.Engine.Build.BuildSeverity.Error);
            var warnings = last.Diagnostics.Count(d => d.Severity == Borealise.Engine.Build.BuildSeverity.Warning);
            _state.Text = last.Succeeded ? $"Last build succeeded in {last.Duration.TotalSeconds:0.0} s ({warnings} warnings)" : $"Last build failed: {errors} errors, {warnings} warnings (see the Console)";
            _state.Foreground = last.Succeeded ? ShellTheme.Success : ShellTheme.Error;
        }
        else
        {
            _state.Text = null;
        }
    }

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => click();
        return button;
    }
}
