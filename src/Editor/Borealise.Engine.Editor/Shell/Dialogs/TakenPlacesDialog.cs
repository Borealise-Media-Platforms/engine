// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Files are copied into the project and some of their places are taken: nothing is written over without this answer.</summary>
internal sealed class TakenPlacesDialog : ShellDialog
{
    private const int Named = 8;
    private TakenPlaces? _answer;

    public TakenPlacesDialog(IReadOnlyList<string> taken)
        : base("Files with these names are there already", 520)
    {
        ArgumentNullException.ThrowIfNull(taken);
        var names = string.Join('\n', taken.Take(Named)) + (taken.Count > Named ? $"\nand {taken.Count - Named} more" : "");
        void Answer(TakenPlaces answer)
        {
            _answer = answer;
            Close();
        }

        var buttons = Buttons(this, ("Keep both", () => Answer(TakenPlaces.KeepBoth)), ("Replace", () => Answer(TakenPlaces.Replace)), ("Skip these", () => Answer(TakenPlaces.Skip)));
        Content = Body(
            new TextBlock { Text = names, TextWrapping = TextWrapping.Wrap },
            Note("Keep both: the new ones get a number. Replace: the old ones go to the trash, and whatever uses them shows the new ones. Cancel copies nothing."),
            buttons);
    }

    /// <summary>The answer; null: copy nothing.</summary>
    public async Task<TakenPlaces?> AskAsync(Window owner)
    {
        await ShowDialog(owner).ConfigureAwait(true);
        return _answer;
    }
}
