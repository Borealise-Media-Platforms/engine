// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia.Media;
using Borealise.Engine.Editor.Shell.Code;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellCodeTests
{
    [Fact]
    public void ScriptsAreHighlightedByTheirExtension()
    {
        Assert.Equal("C#", CodeDocumentView.Highlighting("Player.cs")?.Name);
        Assert.Equal("JavaScript", CodeDocumentView.Highlighting("Level1.mnvts")?.Name);
        Assert.Null(CodeDocumentView.Highlighting("notes.unknownext"));
    }

    [Fact]
    public void DarkColoursAreLightenedAndLightOnesKept()
    {
        var navy = DarkHighlighting.Lighten(Colors.Navy);
        Assert.True(navy.ToHsl().L >= 0.6);
        Assert.True(navy.B > navy.R); // still blue
        Assert.Equal(Colors.Khaki, DarkHighlighting.Lighten(Colors.Khaki));
    }
}
