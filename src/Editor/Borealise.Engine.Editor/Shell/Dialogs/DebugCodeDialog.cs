// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Tools > Debug C#: which process to attach to, and VS Code's settings for it.</summary>
internal sealed class DebugCodeDialog : ShellDialog
{
    public DebugCodeDialog(EditorApp editor)
        : base("Debug C#", 540)
    {
        var number = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        var copy = new Button { Content = "Copy" };
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(number).ConfigureAwait(true);
            }
        };
        var process = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        process.Children.AddRange([new TextBlock { Text = $"The editor is process {number}", VerticalAlignment = VerticalAlignment.Center }, copy]);

        var said = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false, FontSize = 12 };
        var write = new Button { Content = "Set up VS Code" };
        write.Click += (_, _) =>
        {
            var folder = editor.ShellContext.Session.Project.RootDirectory;
            said.IsVisible = true;
            try
            {
                var problem = DebuggerSetup.Write(folder);
                (said.Text, said.Foreground) = problem is null
                    ? ("Done. In VS Code open the project's folder, press F5 and choose the process.", ShellTheme.Success)
                    : (problem, ShellTheme.Warning);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                (said.Text, said.Foreground) = (ex.Message, ShellTheme.Error);
            }
        };

        Content = Body(
            new TextBlock { Text = "Your scripts run inside the editor. Attach a debugger to it, set breakpoints and press Play.", TextWrapping = TextWrapping.Wrap },
            process,
            Note("Visual Studio: Debug > Attach to Process.\nRider: Run > Attach to Process.\nVS Code: needs the C# extension and the button below."),
            write, said,
            Note("A breakpoint stops the whole editor, not only the game. To keep the editor going, start the game apart with\nbrls run <project> --wait-for-debugger\nand attach to the process it names."));
    }
}
