// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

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
    public void Parse_ReadsNumbersWithEitherDecimalMark(string text, double expected) =>
        Assert.Equal(expected, PropertyEditors.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("1e400")]
    public void Parse_RefusesWhatIsNotAFiniteNumber(string text) => Assert.Null(PropertyEditors.Parse(text));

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
