// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell;
using Borealise.Engine.Editor.Shell.Dialogs;
using Borealise.Engine.Editor.Shell.Properties;

namespace Borealise.Engine.Editor.Tests;

/// <summary>Words that can be read, one set of sizes, and help about every component.</summary>
public sealed class ShellThemeTests
{
    private static double Light(IBrush brush)
    {
        static double Part(byte value) => value / 255d is var v && v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        var color = ((ISolidColorBrush)brush).Color;
        return (0.2126 * Part(color.R)) + (0.7152 * Part(color.G)) + (0.0722 * Part(color.B));
    }

    private static double Contrast(IBrush a, IBrush b) => (Math.Max(Light(a), Light(b)) + 0.05) / (Math.Min(Light(a), Light(b)) + 0.05);

    [Fact]
    public void Words_StandOutFromWhatIsBehindThem()
    {
        IBrush[] grounds = [ShellTheme.Chrome, ShellTheme.ChromeDark, ShellTheme.Card, ShellTheme.CardOver];
        IBrush[] words = [ShellTheme.Text, ShellTheme.Muted, ShellTheme.Warning, ShellTheme.Error, ShellTheme.Success];
        foreach (var (ground, word) in grounds.SelectMany(g => words.Select(w => (g, w))))
        {
            Assert.True(Contrast(ground, word) >= 4.5, $"{word} on {ground}: {Contrast(ground, word):0.0}");
        }

        Assert.All(new[] { ShellTheme.Text, ShellTheme.MutedOnChosen }, w => Assert.True(Contrast(ShellTheme.AccentSoft, w) >= 4.5));
        Assert.True(Contrast(ShellTheme.AccentDeep, Brushes.White) >= 4.5);
        Assert.All(PropertyEditors.AxisBrushes, b => Assert.True(Contrast(b, Brushes.White) >= 4.5, $"{b}: {Contrast(b, Brushes.White):0.0}"));
        Assert.True(Contrast(ShellTheme.Accent, ShellTheme.Chrome) >= 3); // signs and lines
    }

    [Fact]
    public void EveryComponent_SaysWhatItIsFor()
    {
        var types = Build.EngineModuleSet.CreateRegistry().Types.Values;
        Assert.Empty(ComponentCatalog.List(types, () => []).Where(e => e.About.Length == 0).Select(e => e.Name));
    }

    [HelpUrl("https://example.com/fan")]
    private sealed class Fan : Component
    {
        public string Name2 = "";
        public float Force = 1f;
    }

    [Fact]
    public void AnExample_UsesAFieldThatCanBeSet()
    {
        Assert.Equal("var fan = GetComponent<Fan>();\nfan.Name2 = \"Hello\";", HelpDialog.Example(typeof(Fan), [.. MemberInspector.GetMembers(typeof(Fan))]));
        Assert.Equal("var fan = GetComponent<Fan>();", HelpDialog.Example(typeof(Fan), []));
    }

    [Theory]
    [InlineData("https://example.com/a", true)]
    [InlineData("http://example.com", true)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("fan", false)]
    public void AHelpPage_IsOnlyOnTheWeb(string url, bool opens) => Assert.Equal(opens, new HelpUrlAttribute(url).Address is not null);
}
