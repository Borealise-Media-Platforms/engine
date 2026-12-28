// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;
using Avalonia.Input;
using Borealise.Engine.Editor.Shell;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellShortcutTests
{
    [Fact]
    public void InATabWithObjectsOfItsOwn_CutIsNotAboutTheScene_ButSaveAllIs()
    {
        var button = new Border();
        var tab = new Tab { Children = { new StackPanel { Children = { button } } } };
        var ran = new List<string>();
        TopMenu[] menus = [new("Edit", () => [new("Cut", "Ctrl+X", () => ran.Add("cut")), new("Build", "Ctrl+B", () => ran.Add("build"))])];
        foreach (var key in new[] { Avalonia.Input.Key.X, Avalonia.Input.Key.B })
        {
            ShellMenu.RunShortcut(menus, new KeyEventArgs { Key = key, KeyModifiers = KeyModifiers.Control, Source = button }, action => action());
        }

        Assert.Equal(["build"], ran);
        Assert.Single(tab.Children);
    }

    private sealed class Tab : Shell.Docking.ShellPanel
    {
        public override string Title => "Tab";

        public override string Icon => "";

        public override bool HasOwnObjects => true;

        public override void Show()
        {
        }
    }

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
