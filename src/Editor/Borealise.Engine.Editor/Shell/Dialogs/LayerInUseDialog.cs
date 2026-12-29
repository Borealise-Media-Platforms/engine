// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>A layer for drawing that things are on is about to go: says where they are first.</summary>
internal sealed class LayerInUseDialog : ShellDialog
{
    private const int Named = 8;
    private bool _yes;

    public LayerInUseDialog(string layer, IReadOnlyList<(string File, int Count)> uses)
        : base($"Things are on {layer}", 520)
    {
        ArgumentNullException.ThrowIfNull(uses);
        var names = string.Join('\n', uses.Take(Named).Select(u => $"{u.File}: {u.Count}")) + (uses.Count > Named ? $"\nand {uses.Count - Named} more" : "");
        Content = Body(
            new TextBlock { Text = names, TextWrapping = TextWrapping.Wrap },
            Note("They will count as on Default, with the Sorting Order they have. Nothing is written before you save the settings."),
            Buttons(this, ("Take it away", () =>
            {
                _yes = true;
                Close();
            })));
    }

    public async Task<bool> AskAsync(Window owner)
    {
        await ShowDialog(owner).ConfigureAwait(true);
        return _yes;
    }
}
