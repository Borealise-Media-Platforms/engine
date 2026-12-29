// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Runtime;

namespace Borealise.Engine.Runtime.Tests;

/// <summary>The "version" of a project file.</summary>
public sealed class ProjectVersionTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("7", "7.0.0")]
    [InlineData("0.1.886", "0.1.886")]
    [InlineData("1.2.3.4", null)]
    [InlineData("1.-2", null)]
    [InlineData("1.2 ", null)]
    [InlineData("v1", null)]
    [InlineData("99999999999", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void AVersion_IsOneToThreeNumbers(string? text, string? expected) => Assert.Equal(expected, GameProject.TryParseVersion(text)?.ToString());
}
