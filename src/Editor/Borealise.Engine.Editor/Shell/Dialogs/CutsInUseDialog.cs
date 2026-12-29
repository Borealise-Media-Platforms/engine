// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Cuts that something in the project shows are about to go: says where they are used first.</summary>
internal sealed class CutsInUseDialog : ShellDialog
{
    private const int Named = 8;
    private bool _yes;

    public CutsInUseDialog(IReadOnlyList<(string File, IReadOnlyList<string> Cuts)> uses)
        : base("These cuts are used", 520)
    {
        ArgumentNullException.ThrowIfNull(uses);
        var names = string.Join('\n', uses.Take(Named).Select(u => $"{u.File}: {string.Join(", ", u.Cuts.Take(4))}{(u.Cuts.Count > 4 ? "..." : "")}")) + (uses.Count > Named ? $"\nand {uses.Count - Named} more" : "");
        Content = Body(
            new TextBlock { Text = names, TextWrapping = TextWrapping.Wrap },
            Note("What shows them will show the sign of a missing picture. You can undo it, and nothing is written before you save."),
            Buttons(this, ("Remove them", () =>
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
