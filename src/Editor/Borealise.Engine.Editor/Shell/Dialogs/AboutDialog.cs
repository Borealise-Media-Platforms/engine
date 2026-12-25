// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Help > About: the editor's engine build (version, build number, commit, date, dirty state), copyable for bug reports.</summary>
internal sealed class AboutDialog : ShellDialog
{
    public AboutDialog()
        : base("About Borealise.Engine", 560)
    {
        var copy = new Button { Content = "Copy to clipboard" };
        copy.Click += (_, _) => _ = Clipboard?.SetTextAsync(EngineVersion.Describe());
        List<(string, string)> rows =
        [
            ("Version", EngineVersion.Version),
            ("Build number", EngineVersion.Build.ToString(CultureInfo.InvariantCulture)),
            ("Commit", EngineVersion.CommitHash),
            ("Branch", EngineVersion.Branch),
            ("Built", EngineVersion.BuildTimestampUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)),
            ("Configuration", EngineVersion.BuildConfiguration),
            ("Build ID", EngineVersion.BuildId),
            ("Dirty", EngineVersion.IsDirtyBuild ? "yes: built from a modified working tree, not exactly this commit" : "no"),
        ];
        if (EngineVersion.SourceProblem is { } problem)
        {
            rows.Add(("Source", problem));
        }

        Content = Body(
            new TextBlock { Text = $"Borealise.Engine {EngineVersion.Version}", FontSize = 16, FontWeight = FontWeight.SemiBold },
            Note($"{EngineCredits.Line}. {EngineCredits.Origin}."),
            Note(EngineVersion.IsDevelopmentBuild ? "Development build: built with dotnet build, no build number." : $"Build {EngineVersion.Build} of the {EngineVersion.Channel} channel."),
            Rows(rows),
            copy);
    }
}
