// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;
using Avalonia.Input;
using Borealise.Engine.Editor.Shell;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellShortcutTests
{
    [Theory]
    [InlineData(Avalonia.Input.Key.D, KeyModifiers.Control, false, "duplicate")]
    [InlineData(Avalonia.Input.Key.D, KeyModifiers.Control, true, null)] // typing: never the selected object
    [InlineData(Avalonia.Input.Key.S, KeyModifiers.Control, true, "save")]
    [InlineData(Avalonia.Input.Key.Y, KeyModifiers.Control, false, "redo")]
    [InlineData(Avalonia.Input.Key.Z, KeyModifiers.Control | KeyModifiers.Shift, false, "redo")]
    [InlineData(Avalonia.Input.Key.Z, KeyModifiers.Control | KeyModifiers.Shift, true, null)]
    public void AShortcutRunsItsEntry_UnlessItIsAboutTheTextBeingTyped(Avalonia.Input.Key key, KeyModifiers modifiers, bool typing, string? expected)
    {
        string? ran = null;
        TopMenu[] menus = [new("Edit", () =>
        [
            new("Redo", "Ctrl+Y", () => ran = "redo"),
            new("Duplicate", "Ctrl+D", () => ran = "duplicate"),
            new("Save", "Ctrl+S", () => ran = "save"),
        ])];
        var pressed = new KeyEventArgs { Key = key, KeyModifiers = modifiers, Source = typing ? new TextBox() : new Border() };
        Assert.Equal(expected is not null, ShellMenu.RunShortcut(menus, pressed, action => action()));
        Assert.Equal(expected, ran);
    }
}
