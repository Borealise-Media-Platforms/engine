// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Borealise.Engine.Platform;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The Avalonia application around the editor: dark Fluent controls, one <see cref="ShellWindow"/>. Built in code (no
/// XAML) so the editor needs no XAML compiler. <see cref="Run"/> starts it on a thread of its own, single-threaded
/// apartment as Windows' clipboard and drag and drop need, and returns when the window closes.
/// </summary>
internal sealed class ShellApp : Avalonia.Application
{
    private static ShellWindow? _main;
    private static Action<ShellApp>? _started;

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme { Palettes = { [ThemeVariant.Dark] = new ColorPaletteResources { Accent = ShellTheme.AccentColor } } }); // one accent, Fluent's controls too
        foreach (var (key, value) in ShellTheme.Resources())
        {
            Resources[key] = value;
        }

        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://AvaloniaEdit")) { Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml") });
        Styles.Add(ShellTheme.Styles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = _main;
        }

        _started?.Invoke(this);

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Runs the editor in the shell until its window closes; false when graphics could not start (the window and stderr said why).</summary>
    public static bool Run(EditorApp game, GameWindowOptions options)
    {
        Start("Editor UI", _ => { }, () => _main = new ShellWindow(game, options));
        return _main?.StartFailure is null;
    }

    /// <summary>Runs the application on a thread of its own until its main window closes. Once a process: Avalonia starts no second time.</summary>
    /// <param name="started">Gets the application once it runs, to give it a window.</param>
    /// <param name="setUp">Runs before, when the platform is there.</param>
    public static void Start(string name, Action<ShellApp> started, Action? setUp = null)
    {
        _started = started;
        var thread = new Thread(() => AppBuilder.Configure<ShellApp>()
                .UsePlatformDetect()
                // The shell draws on the GPU (ANGLE or WGL, GLX or EGL); software only where nothing else works, since
                // it would take the frame time the engine's view needs.
                .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
                .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software] })
                .AfterSetup(_ => setUp?.Invoke())
                .StartWithClassicDesktopLifetime([], ShutdownMode.OnMainWindowClose))
        { Name = name };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
        thread.Join();
    }
}
