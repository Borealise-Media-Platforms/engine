// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using MNVTEngine.Platform;

namespace MNVTEngine.Editor.Shell;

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
