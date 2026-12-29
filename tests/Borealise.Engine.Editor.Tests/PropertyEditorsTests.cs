// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Mathematics;
using Xunit;

namespace Borealise.Engine.Editor.Tests;

public sealed class PropertyEditorsTests
{
    [Theory]
    [InlineData("1.5", 1.5)]
    [InlineData(" 2,25 ", 2.25)]
    [InlineData("-3e2", -300)]
    [InlineData("1920/2", 960)]
    [InlineData("5*3+1", 16)]
    [InlineData("1 + 2 * -(3 - 1,5)", -2)]
    [InlineData("7 % 4", 3)]
    [InlineData("2e2/4", 50)]
    public void Parse_ReadsNumbersWithEitherDecimalMark(string text, double expected) =>
        Assert.Equal(expected, PropertyEditors.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("1e400")]
    [InlineData("1/0")]
    [InlineData("5*")]
    [InlineData("(1+2")]
    [InlineData("1 2")]
    [InlineData("2e+x")]
    public void Parse_RefusesWhatIsNotAFiniteNumber(string text) => Assert.Null(PropertyEditors.Parse(text));

    [Fact]
    public void ASum_IsShownAsItsResult_AndAPlainNumberAsTyped()
    {
        Assert.Equal("960", Sums.Result("1920/2"));
        Assert.Null(Sums.Result("0.123456789"));
        Assert.Null(Sums.Result("abc"));
        Assert.Null(Sums.Read(new string('(', 5000)));
    }

    [Fact]
    public void TypedText_IsApplied_ThoughThePanelShowsItsValuesMeanwhile()
    {
        var applied = new List<string>();
        bool? Apply(string text)
        {
            if (text == "abc")
            {
                return null;
            }

            applied.Add(text);
            return true;
        }

        var field = new FieldText();
        Assert.True(field.Show("-4", typing: false));
        Assert.False(field.Show("-4", typing: true)); // somebody types 2.5 while the panel refreshes
        Assert.True(field.Take("2.5", Apply));
        Assert.True(field.Take("2.5", Apply)); // Enter, then the field is left: once is enough
        Assert.False(field.Take("abc", Apply));
        Assert.Equal("2.5", field.Shown);
        Assert.Equal(["2.5"], applied);
    }

    [Fact]
    public void Hex_RoundTripsAColor()
    {
        var color = new Color(1f, 0.5f, 0f, 0.25f);
        var hex = PropertyEditors.Hex(color);

        Assert.Equal("#FF800040", hex);
        Assert.Equal(hex, PropertyEditors.Hex(PropertyEditors.TryHex(hex)!.Value));
    }

    [Fact]
    public void TryHex_TakesSixDigitsAsOpaqueAndRefusesOtherLengths()
    {
        Assert.Equal(1f, PropertyEditors.TryHex("#102030")!.Value.A);
        Assert.Null(PropertyEditors.TryHex("#12345"));
        Assert.Null(PropertyEditors.TryHex("zzzzzz"));
    }
}
