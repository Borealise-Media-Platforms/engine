// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Shell.UIEditor;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellUIEditorTests
{
    private static readonly UIValueRows Rows = new(_ => null, _ => "", _ => { });

    [Fact]
    public void TypedValuesParseAsTheInspectorShowsThem()
    {
        Assert.Equal(new Thickness(1, 2, 3, 4), Rows.Parse(typeof(Thickness), "1, 2, 3, 4"));
        Assert.Equal(new Thickness(5, 5, 5, 5), Rows.Parse(typeof(Thickness), "5"));
        Assert.Equal(new Vector2(0.5f, 1f), Rows.Parse(typeof(Vector2), "0.5, 1"));
        Assert.Equal(UIUnit.Parse("50%"), Rows.Parse(typeof(UIUnit), "50%"));
        Assert.Equal(3, Rows.Parse(typeof(int), "3"));
    }

    [Fact]
    public void AValueThatDoesNotParseIsNull()
    {
        Assert.Null(Rows.Parse(typeof(Vector2), "1"));
        Assert.Null(Rows.Parse(typeof(float), "abc"));
        Assert.Null(Rows.Parse(typeof(UIUnit), "wide"));
    }
}
