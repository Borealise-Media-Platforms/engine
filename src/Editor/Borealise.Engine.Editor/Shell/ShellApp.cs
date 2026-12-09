// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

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

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://AvaloniaEdit")) { Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml") });
        Styles.Add(ShellTheme.Styles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = _main;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Runs the editor in the shell until its window closes; false when graphics could not start (the reason is written to stderr).</summary>
    public static bool Run(EditorApp game, GameWindowOptions options)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            AppBuilder.Configure<ShellApp>()
                .UsePlatformDetect()
                // The shell draws on the GPU (ANGLE or WGL, GLX or EGL); software only where nothing else works, since
                // it would take the frame time the engine's view needs.
                .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
                .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software] })
                .AfterSetup(_ => _main = new ShellWindow(game, options))
                .StartWithClassicDesktopLifetime([], ShutdownMode.OnMainWindowClose);
            failure = _main?.StartFailure;
        })
        { Name = "Editor UI" };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            Console.Error.WriteLine($"Graphics could not start: {failure.Message}");
        }

        return failure is null;
    }
}
