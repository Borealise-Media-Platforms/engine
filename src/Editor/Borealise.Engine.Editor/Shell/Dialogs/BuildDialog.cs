// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Runtime;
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
    private string _appId;
    private AndroidOrientation? _held;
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
            Button("Build", () => Start(run: false)),
            Button("Build and Run", () => Start(run: true)),
            Button("Validate", editor.ShellValidateBuild),
        ]);
        var folder = Button("Open Folder", () => editor.ShellOpenFolder(editor.ShellBuild.OutputDirectory));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.AddRange([_buttons, folder]);
        Fill();
        var browser = Button("Publish for the Browser...", editor.ShellPublishForTheBrowser);
        ToolTip.SetTip(browser, "One ZIP for itch.io or any web space, whatever the profile above says. 2D games only.");
        var project = editor.ShellContext.Session.Project;
        _appId = project.Android.ApplicationId ?? "";
        _held = project.Android.Orientation;
        var wrong = Note("");
        (wrong.Foreground, wrong.IsVisible) = (ShellTheme.Error, false);
        var appId = Text("App id", _appId, v =>
        {
            _appId = v.Trim();
            wrong.IsVisible = _appId.Length > 0 && !AndroidSettings.IsValidApplicationId(_appId);
            wrong.Text = "Parts of letters, digits and _ with dots between, such as com.mystudio.mygame. It is not saved like this.";
        });
        ToolTip.SetTip(appId, "The app's name for Android, such as com.mystudio.mygame. Choose it before the first release: an update must have the same one.");
        string[] ways = ["Automatic", "On its side", "Upright", "Every way"];
        var held = Combo("Held", ways, _held is { } h ? (int)h + 1 : 0, i => _held = i == 0 ? null : (AndroidOrientation)(i - 1));
        ToolTip.SetTip(held, "Automatic: games on the side, apps every way.");
        var android = new StackPanel { Spacing = 6 };
        android.Children.AddRange([new TextBlock { Text = "Android", FontWeight = Avalonia.Media.FontWeight.SemiBold }, appId, wrong, held]);
        Content = Body(_settings, _summary, Note("Profiles are defined in the project file (\"buildProfiles\"); see docs/build-system/building.md."), row, browser, android, _state);
        _timer.Tick += (_, _) => ShowState();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            SaveAndroid();
        };
        ShowState();
    }

    private void Start(bool run)
    {
        SaveAndroid();
        _editor.ShellStartBuild(run);
    }

    /// <summary>Into the project file, when it changed and is right.</summary>
    private void SaveAndroid()
    {
        var project = _editor.ShellContext.Session.Project;
        var id = _appId.Length > 0 ? _appId : null;
        if ((id == project.Android.ApplicationId && _held == project.Android.Orientation) || (id is not null && !AndroidSettings.IsValidApplicationId(id)))
        {
            return;
        }

        try
        {
            project.SaveAndroid(new AndroidSettings { ApplicationId = id, Orientation = _held });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            EditorLog.ActionFailed(_editor.ShellContext.Logger, ex, "Save the Android settings");
        }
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
