// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scenes.Tests;

public sealed class ApplicationTests
{
    [Theory]
    [InlineData("https://example.com/download", true)]
    [InlineData("http://example.com/", true)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("javascript:alert(1)", false)]
    public void OnlyWebAddresses_AreOpened(string address, bool opened)
    {
        Assert.Equal(opened, Application.IsWebAddress(new Uri(address)));
    }

    [Fact]
    public void RelativeAddresses_AreRefused_WithoutStartingAnything()
    {
        Assert.False(Application.IsWebAddress(new Uri("download", UriKind.Relative)));
        Assert.False(Application.OpenUrl(new Uri("C:/game/evil.exe")));
    }

    [Fact]
    public void A_HostsOpener_GetsWebAddresses_Only()
    {
        var opened = new List<Uri>();
        Application.UrlOpener = url => { opened.Add(url); return true; };
        try
        {
            Assert.True(Application.OpenUrl(new Uri("https://example.com/checkout")));
            Assert.False(Application.OpenUrl(new Uri("file:///C:/Windows/System32/calc.exe")));
            Assert.Equal([new Uri("https://example.com/checkout")], opened);
        }
        finally
        {
            Application.UrlOpener = null;
        }
    }
}
