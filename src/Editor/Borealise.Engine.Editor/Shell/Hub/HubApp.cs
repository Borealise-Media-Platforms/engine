// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Hub;

/// <summary>
/// The Project Hub as an application of its own: it runs before there is an editor, and the project that is chosen opens in
/// a new process of it (Avalonia starts once a process).
/// </summary>
internal static class HubApp
{
    /// <summary>Shows the hub until it closes; the chosen project's file, or null.</summary>
    /// <param name="open">A project to open at once (asks for its profile when it needs one).</param>
    /// <param name="closeAfter">Closes by itself after this many seconds and saves a picture of itself (for tests); null: never.</param>
    public static string? Run(RecentProjects recent, string? open, (double Seconds, string? Screenshot)? closeAfter)
    {
        HubWindow? hub = null;
        ShellApp.Start("Project Hub", app =>
        {
            hub = new HubWindow(recent, open, closeAfter);
            ((IClassicDesktopStyleApplicationLifetime)app.ApplicationLifetime!).MainWindow = hub;
        });
        return hub?.SelectedProject;
    }

    /// <summary>Starts the editor on a project, as this one was started: by its program or through <c>dotnet</c>.</summary>
    public static void OpenEditor(string? project, IEnumerable<string> options)
    {
        var program = Environment.ProcessPath ?? throw new InvalidOperationException("The editor does not know its own program.");
        var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(typeof(HubApp).Assembly.Location);
        }

        if (project is not null)
        {
            start.ArgumentList.Add(project);
        }

        foreach (var option in options)
        {
            start.ArgumentList.Add(option);
        }

        System.Diagnostics.Process.Start(start)?.Dispose();
    }
}
