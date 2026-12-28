// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Tests;

public sealed class UIThemeEditingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-themes").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Themes_AreAdded_Changed_Undone_AndWritten()
    {
        var folder = Path.Combine(_root, "Assets");
        Directory.CreateDirectory(folder);
        var assets = AssetDatabase.OpenForEditing(folder, Path.Combine(_root, "Library"));
        var themes = new UIThemeEditing(assets, folder);
        themes.Load();
        Assert.Null(themes.Shown);
        themes.Save();
        Assert.False(File.Exists(Path.Combine(folder, "UI", UIThemeSet.FileName))); // nothing to write

        themes.Add(UIThemeColors.Ready[0]);
        themes.Add(themes.Shown!);
        Assert.Equal(["Dark", "Dark 2"], themes.Names);
        Assert.False(themes.Change(t => t with { Name = "Dark" }));
        Assert.True(themes.Change(t => t with { Name = "Mine", Rounding = 12f }));
        themes.MakeFirst();
        themes.Save();
        Assert.NotNull(UIThemeFiles.Find(assets));

        themes.Change(t => t with { Rounding = 20f });
        themes.Save();
        themes.Change(t => t with { Rounding = 30f });
        themes.Undo();
        Assert.Equal(20f, themes.Shown!.Rounding); // what was not written yet
        themes.Undo();
        Assert.Equal(12f, themes.Shown!.Rounding);
        themes.Redo();
        themes.Redo();
        Assert.Equal(30f, themes.Shown!.Rounding);
        themes.Undo();
        themes.Undo();

        var again = new UIThemeEditing(assets, folder);
        again.Load();
        Assert.Equal(["Mine", "Dark"], again.Names);
        Assert.Equal(12f, again.Shown!.Rounding);
        again.Remove();
        Assert.Equal("Dark", again.Shown!.Name);
    }
}
