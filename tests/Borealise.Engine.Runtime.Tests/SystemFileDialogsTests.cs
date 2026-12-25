// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Xunit;

namespace Borealise.Engine.Runtime.Tests;

public sealed class SystemFileDialogsTests
{
    private static readonly FileKind[] Kinds = [new("Pictures", "png", "jpg"), new("Notes", "txt")];

    [Fact]
    public void Zenity_IsAskedWithTitleNameAndKinds()
    {
        Assert.Equal(["--file-selection", "--title=Pick; rm -rf", "--file-filter=Pictures | *.png *.jpg", "--file-filter=Notes | *.txt"], SystemFileDialogs.Arguments(zenity: true, save: false, "Pick; rm -rf", "", Kinds));
        Assert.Contains("--filename=a b.png", SystemFileDialogs.Arguments(zenity: true, save: true, "Save", "a b.png", Kinds));
        Assert.Contains("--confirm-overwrite", SystemFileDialogs.Arguments(zenity: true, save: true, "Save", "a", []));
    }

    [Fact]
    public void KDialog_IsAskedTheSame() =>
        Assert.Equal(["--title", "Save", "--getsavefilename", "a.png", "*.png *.jpg|Pictures\n*.txt|Notes"], SystemFileDialogs.Arguments(zenity: false, save: true, "Save", "a.png", Kinds));

    [Theory]
    [InlineData("/tmp/a", "/tmp/a.png")]
    [InlineData("/tmp/a.jpg", "/tmp/a.jpg")]
    public void AMissingExtension_IsTheFirstKinds(string typed, string saved) => Assert.Equal(saved, SystemFileDialogs.WithExtension(typed, Kinds));
}
