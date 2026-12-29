// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell;
using Borealise.Engine.Editor.Shell.Code;
using Borealise.Engine.Editor.Shell.Properties;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellCodeTests
{
    private static readonly (byte, byte, byte) CodeBack = (0x13, 0x14, 0x17); // ShellTheme.ChromeDark

    private static (byte, byte, byte) Rgb(Color color) => (color.R, color.G, color.B);

    private static (byte, byte, byte) Rgb(IBrush brush) => Rgb(((ISolidColorBrush)brush).Color);

    [Fact]
    public void FilesAreColouredByTheirExtension()
    {
        Assert.Equal(ScriptLanguage.CSharp, CodeColors.LanguageOf("Player.cs"));
        Assert.Equal(ScriptLanguage.Brlss, CodeColors.LanguageOf("Level1.brlss"));
        Assert.Equal(ScriptLanguage.CSharp, CodeColors.LanguageOf("Water.frag"));
        Assert.Null(CodeColors.LanguageOf("notes.txt"));
    }

    [Fact]
    public void EveryColourCanBeRead()
    {
        Assert.Equal(CodeBack, Rgb(ShellTheme.ChromeDark));
        Assert.Equal(21, Contrast.Of((0, 0, 0), (255, 255, 255)), 3);
        Assert.Equal(1, Contrast.Of((9, 80, 7), (9, 80, 7)), 3);
        foreach (var token in Enum.GetValues<TokenClass>())
        {
            Assert.True(CodeColors.ColorOf(token) is not { } color || Contrast.Of(Rgb(color), CodeBack) >= 4.5, $"{token}");
        }

        var white = Brushes.White;
        (IBrush Text, IBrush Back)[] pairs =
        [
            (ShellTheme.Text, ShellTheme.Chrome), (ShellTheme.Muted, ShellTheme.Chrome), (ShellTheme.Muted, ShellTheme.ChromeDark), (ShellTheme.Text, ShellTheme.AccentSoft),
            (ShellTheme.MutedOnChosen, ShellTheme.AccentSoft), (ShellTheme.Warning, ShellTheme.Chrome), (ShellTheme.Error, ShellTheme.Chrome),
            .. PropertyEditors.AxisBrushes.Select(b => (white, b)),
        ];
        Assert.All(pairs, p => Assert.True(Contrast.Of(Rgb(p.Text), Rgb(p.Back)) >= 4.5, $"{p.Text} on {p.Back}: {Contrast.Of(Rgb(p.Text), Rgb(p.Back)):0.0}"));
    }

    [Fact]
    public void ALongScriptIsSplitQuickly()
    {
        var text = string.Concat(Enumerable.Repeat("    public float Speed = 4.5f; // how fast\n", 5000));
        SyntaxHighlighter.Highlight(text, ScriptLanguage.CSharp); // compiled by now
        var watch = Stopwatch.StartNew();
        Assert.Equal(5001, SyntaxHighlighter.Highlight(text, ScriptLanguage.CSharp).LineCount);
        TestContext.Current.TestOutputHelper?.WriteLine($"{watch.Elapsed.TotalMilliseconds:0.0} ms");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.Elapsed}");
    }
}
