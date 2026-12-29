// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Build;
using Borealise.Engine.Runtime;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;
using static Borealise.Engine.Editor.Shell.Dialogs.SettingsRows;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Build > Build Settings, as the ImGui window had it: the profile, the scripting backend and obfuscation for this
/// session, what the profile builds and where, Build, Build and Run, Validate Open Folder and Publish for the Browser, and the build's stages
/// (refreshed while the window is open), how it ended, what to do about its errors and what takes the space.
/// </summary>
internal sealed class BuildDialog : ShellDialog
{
    private static readonly string[] Schemes = ["Letters (short ASCII)", "Unicode (accented-I glyphs)"];
    private readonly EditorApp _editor;
    private string _appId;
    private AndroidOrientation? _held;
    private bool _googlePlay;
    private readonly TextBlock _key = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _keyButton = new();
    private readonly StackPanel _settings = new() { Spacing = 6 };
    private readonly TextBlock _summary = Note("");
    private readonly TextBlock _state = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel _steps = new() { Spacing = 2 };
    private readonly StackPanel _after = new() { Spacing = 6 };
    private readonly Button _stop;
    private object? _shown; // the result _after is about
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
        _stop = Button("Stop", editor.ShellBuild.Cancel);
        ToolTip.SetTip(_stop, "Stops the build. The game built before stays as it is.");
        row.Children.AddRange([_buttons, _stop, folder]);
        Fill();
        var browser = Button("Publish for the Browser...", editor.ShellPublishForTheBrowser);
        ToolTip.SetTip(browser, "One ZIP for itch.io or any web space, whatever the profile above says. 2D games only.");
        var project = editor.ShellContext.Session.Project;
        _appId = project.Android.ApplicationId ?? "";
        (_held, _googlePlay) = (project.Android.Orientation, project.Android.GooglePlay);
        var wrong = Note("");
        (wrong.Foreground, wrong.IsVisible) = (ShellTheme.Error, false);
        var appId = Text("App id", _appId, v =>
        {
            _appId = v.Trim();
            wrong.IsVisible = _appId.Length > 0 && !AndroidSettings.IsValidApplicationId(_appId);
            ShowKey();
            wrong.Text = "Parts of letters, digits and _ with dots between, such as com.mystudio.mygame. It is not saved like this.";
        });
        ToolTip.SetTip(appId, "The app's name for Android, such as com.mystudio.mygame. Choose it before the first release: an update must have the same one.");
        string[] ways = ["Automatic", "On its side", "Upright", "Every way"];
        var held = Combo("Held", ways, _held is { } h ? (int)h + 1 : 0, i => _held = i == 0 ? null : (AndroidOrientation)(i - 1));
        ToolTip.SetTip(held, "Automatic: games on the side, apps every way.");
        var play = Check("For Google Play", _googlePlay, v => _googlePlay = v);
        ToolTip.SetTip(play, "Makes an app bundle (.aab) beside the APK: Google Play takes nothing else. The APK is still the one to try on a phone.");
        _keyButton.Click += (_, _) => MakeOrShowKey();
        var key = new DockPanel();
        DockPanel.SetDock(_keyButton, Dock.Right);
        key.Children.AddRange([_keyButton, _key]);
        ShowKey();
        var android = new StackPanel { Spacing = 6 };
        android.Children.AddRange([new TextBlock { Text = "Android", FontWeight = Avalonia.Media.FontWeight.SemiBold }, appId, wrong, held, play, key]);
        var profiles = Button("Edit the Profiles...", () => editor.ShellWindows?.Invoke("Project Settings"));
        ToolTip.SetTip(profiles, "Edit > Project Settings, the page Builds");
        var all = new ScrollViewer { Content = Body(_settings, _summary, profiles, row, _state, _steps, _after, browser, android) };
        Content = all;
        _timer.Tick += (_, _) => ShowState();
        Opened += (_, _) =>
        {
            _timer.Start();
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                all.MaxHeight = Math.Max(300, (screen.WorkingArea.Height / screen.Scaling) - (Position.Y / screen.Scaling) - 40); // a small screen: it scrolls instead of going past the edge
            }
        };
        editor.ShellProjectChanged += Fill; // the profiles may be others after Project Settings
        Closed += (_, _) =>
        {
            _timer.Stop();
            editor.ShellProjectChanged -= Fill;
            SaveAndroid();
        };
        ShowState();
    }

    private void Start(bool run)
    {
        SaveAndroid();
        _editor.ShellStartBuild(run);
    }

    // The key goes with the id: another id is another app.
    private AndroidKey Key()
    {
        var project = _editor.ShellContext.Session.Project;
        return AndroidKey.For(AndroidSettings.IsValidApplicationId(_appId) ? _appId : AndroidExport.ApplicationId(project));
    }

    private void ShowKey()
    {
        var exists = Key().Exists;
        _key.Text = exists
            ? "Signed with the game's own key. Keep a copy of its folder in a safe place: without it nobody gets updates."
            : "Signed with this computer's test key: fine to try, not to release. A game that is out already goes on with the key it has.";
        _keyButton.Content = exists ? "Show Key" : "Create Key";
    }

    private async void MakeOrShowKey()
    {
        var key = Key();
        if (key.Exists)
        {
            _editor.ShellShowInFiles(key.Keystore);
            return;
        }

        SaveAndroid();
        (_keyButton.IsEnabled, _key.Text) = (false, "Making the key...");
        string? failed;
        try
        {
            failed = await key.CreateAsync(_editor.ShellContext.Session.Project.Name, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = ex.Message;
        }

        _keyButton.IsEnabled = true;
        ShowKey();
        _key.Text = failed ?? _key.Text;
    }

    /// <summary>Into the project file, when it changed and is right.</summary>
    private void SaveAndroid()
    {
        var project = _editor.ShellContext.Session.Project;
        var id = _appId.Length > 0 ? _appId : null;
        if ((id == project.Android.ApplicationId && _held == project.Android.Orientation && _googlePlay == project.Android.GooglePlay) || (id is not null && !AndroidSettings.IsValidApplicationId(id)))
        {
            return;
        }

        try
        {
            project.SaveAndroid(new AndroidSettings { ApplicationId = id, Orientation = _held, GooglePlay = _googlePlay });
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
        var quick = Check("Quick build", build.Quick, v =>
        {
            build.Quick = v;
            Dispatcher.UIThread.Post(Fill); // the output folder is another one
        });
        ToolTip.SetTip(quick, "To try the game, not to give it away: packed less and starting slower, but built sooner. It goes into Builds/quick.");
        _settings.Children.Clear();
        _settings.Children.AddRange([
            Combo("Profile", names, Array.IndexOf(names, profile.Name), i =>
            {
                build.Profile = names[i];
                Dispatcher.UIThread.Post(Fill); // the backend's default and the summary follow the profile
            }),
            backend, obfuscate, scheme, quick,
        ]);
        _summary.Text = $"{profile.Configuration}, {profile.Target}, {build.EffectiveScriptingBackend.ToUpperInvariant()}, console window: {(profile.ShowsConsole ? "yes" : "no")}\nOutput: {build.OutputDirectory}";
    }

    private void ShowState()
    {
        var build = _editor.ShellBuild;
        _buttons.IsEnabled = !build.IsBusy;
        _stop.IsVisible = build.IsBuilding;
        ShowSteps(build);
        ShowAfter(build);
        if (build.Status is { } status)
        {
            (_state.Text, _state.Foreground) = (status, ShellTheme.Warning);
        }
        else if (build.WasCancelled)
        {
            (_state.Text, _state.Foreground) = ("The build was stopped. The game built before is as it was.", ShellTheme.Muted);
        }
        else if (build.LastBuild is { } last)
        {
            var errors = last.Diagnostics.Count(d => d.Severity == Borealise.Engine.Build.BuildSeverity.Error);
            var warnings = last.Diagnostics.Count(d => d.Severity == Borealise.Engine.Build.BuildSeverity.Warning);
            _state.Text = last.Succeeded ? $"Last build succeeded in {last.Duration.TotalSeconds:0.0} s ({warnings} {(warnings == 1 ? "warning" : "warnings")})" : $"Last build failed: {errors} errors, {warnings} warnings (see the Console)";
            _state.Foreground = last.Succeeded ? ShellTheme.Success : ShellTheme.Error;
        }
        else
        {
            _state.Text = null;
        }
    }

    private void ShowSteps(BuildController build)
    {
        var steps = build.Steps;
        var lines = steps.Select((s, i) =>
        {
            var now = build.IsBuilding && i == steps.Count - 1;
            return (Text: string.Create(CultureInfo.InvariantCulture, $"{s.Stage.Name()}  {s.Took.TotalSeconds:0.0} s"), Color: now ? ShellTheme.Text : ShellTheme.Muted);
        }).ToList();
        while (_steps.Children.Count > lines.Count)
        {
            _steps.Children.RemoveAt(_steps.Children.Count - 1);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (i == _steps.Children.Count)
            {
                _steps.Children.Add(Note(""));
            }

            var line = (TextBlock)_steps.Children[i];
            (line.Text, line.Foreground) = lines[i];
        }
    }

    /// <summary>Once for each build that ended: its size, or its first errors with what to do about them.</summary>
    private void ShowAfter(BuildController build)
    {
        var ended = build.IsBuilding || build.WasCancelled ? null : build.LastBuild;
        if (ReferenceEquals(ended, _shown))
        {
            return;
        }

        _shown = ended;
        _after.Children.Clear();
        if (ended is null)
        {
            return;
        }

        if (ended.Succeeded)
        {
            if (ended.Bytes is { } bytes)
            {
                var grew = build.Grew is { } more && Math.Abs(more) >= 1024 ? $", {Size(Math.Abs(more))} {(more > 0 ? "more" : "less")} than before" : "";
                _after.Children.Add(Note($"Size: {Size(bytes)}{grew}"));
            }

            if (BuildReport.Read(ended.OutputDirectory!) is { } report && BuildReport.Biggest(report) is { Count: > 0 } biggest)
            {
                _after.Children.Add(new Expander
                {
                    Header = "What takes the space",
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Content = Note(string.Join('\n', biggest.Select(b => $"{Size(b.Bytes)}  {b.Name}")) + "\n\nImages, sounds and models as they are before packing."),
                });
            }

            return;
        }

        foreach (var error in ended.Diagnostics.Where(d => d.Severity == Borealise.Engine.Build.BuildSeverity.Error).Take(3))
        {
            var first = error.Message.Split('\n')[0];
            _after.Children.Add(new TextBlock { Text = first.Length > 300 ? first[..300] + "..." : first, Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            if (error.Fix is { } fix)
            {
                _after.Children.Add(Note(fix));
            }

            if (error.Code == "BRLB409" && build.GameIsRunning)
            {
                _after.Children.Add(Button("Close the Game and Build Again", () =>
                {
                    build.CloseGame();
                    Start(run: false);
                }));
            }
        }
    }

    private static string Size(long bytes) => bytes >= 1024 * 1024
        ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024d):0.0} MB")
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d:0} KB");

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => click();
        return button;
    }
}
