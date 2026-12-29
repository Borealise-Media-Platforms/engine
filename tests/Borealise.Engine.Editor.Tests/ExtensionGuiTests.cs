// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Borealise.Engine.Editor.Shell.Extensions;

namespace Borealise.Engine.Editor.Tests;

public sealed class ExtensionGuiTests
{
    [Fact]
    public void AField_StaysTheSame_WhenALineComesOrGoesNextToIt()
    {
        var gui = new AvaloniaEditorGui();
        var name = "";
        void Pass(bool hint, bool error)
        {
            gui.Begin();
            if (error)
            {
                gui.ErrorText("No such folder.");
            }

            gui.Heading("New");
            gui.TextField("Name", ref name);
            if (hint)
            {
                gui.Muted("Give it a name first.");
            }

            gui.TextField("Folder", ref name);
            gui.End();
        }

        Pass(hint: true, error: false);
        var fields = Fields(gui.View);
        Assert.Equal(2, fields.Count);
        Pass(hint: false, error: false);
        Assert.Equal(fields, Fields(gui.View));
        Pass(hint: true, error: true);
        Assert.Equal(fields, Fields(gui.View));
    }

    [Fact]
    public void ASection_IsOpenFromTheStart_WhenItSaysSo()
    {
        var gui = new AvaloniaEditorGui();
        gui.Begin();
        Assert.True(gui.Section("Shown"));
        Assert.False(gui.Section("Folded", openByDefault: false));
        gui.End();
    }

    private static List<TextBox> Fields(Control view) => view switch
    {
        TextBox box => [box],
        Panel panel => [.. panel.Children.SelectMany(Fields)],
        _ => [],
    };
}
