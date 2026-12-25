// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.IO.Compression;
using System.Net;
using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Tests;

public sealed class WebPublisherTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-publish-").FullName;
    private readonly List<string> _did = [], _ready = [];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private GameProject Project(string profile)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), $$"""{ "schemaVersion": 2, "name": "Żaba & Co", "profile": "{{profile}}", "startupScene": "Scenes/Main.brls" }""");
        return GameProject.Load(_root);
    }

    private void WriteSite()
    {
        foreach (var file in new[] { "index.html", "brls.1.js", "brls.1.js.br", "brls.1.js.gz", "_framework/dotnet.js", "music.gz" })
        {
            var path = Path.Combine(_root, "Builds", "web", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file);
        }
    }

    private WebPublishWork Work(bool? tools = true, bool may = true, string? missing = null, string? install = null, Func<CancellationToken, Task>? building = null) => new(
        () => missing,
        _ => Task.FromResult(tools),
        () => may,
        (progress, _) =>
        {
            _did.Add("install");
            progress("Downloading");
            return Task.FromResult(install);
        },
        async stop =>
        {
            _did.Add("build");
            await (building?.Invoke(stop) ?? Task.CompletedTask);
            WriteSite();
            return new BuildResult(true, null, null, null, [], TimeSpan.Zero);
        });

    private WebPublisher Publisher(WebPublishWork work, string profile = "2d") => new(Project(profile), _ => { }, _ready.Add, () => work);

    [Fact]
    public async Task A2DProject_BecomesOneZip_WithItsPageAtTheTop()
    {
        using var web = Publisher(Work());
        web.Start();
        await web.Working;

        Assert.Equal((WebPublishStep.Done, false), (web.State.Step, web.IsWorking));
        Assert.Equal([web.Zip], _ready);
        Assert.True(web.HasNews); // nobody looked yet: the menu shows it instead of building again
        web.Seen();
        Assert.False(web.HasNews);
        Assert.Equal("aba---Co-web.zip", Path.GetFileName(web.Zip));
        using var zip = ZipFile.OpenRead(web.Zip);
        Assert.Equal(["_framework/dotnet.js", "brls.1.js", "index.html", "music.gz"], zip.Entries.Select(e => e.FullName)); // without the packed copies

        using var http = new HttpClient();
        var page = await http.GetAsync(web.Try(), TestContext.Current.CancellationToken);
        Assert.Equal(("index.html", "text/html"), (await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), page.Content.Headers.ContentType?.MediaType));
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(new Uri(web.Try(), "%2e%2e/%2e%2e/Game.brlsproj"), TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public void A3DProject_IsToldAtOnce()
    {
        using var web = Publisher(Work(), "3d");
        web.Start();
        Assert.Equal(WebPublishStep.Impossible, web.State.Step);
        Assert.Contains("3D games do not run in the browser yet", web.State.Text, StringComparison.Ordinal);
        Assert.Empty(_did);
    }

    [Fact]
    public async Task MissingTools_AreAskedAbout_ThenInstalled_ThenItGoesOn()
    {
        using var web = Publisher(Work(tools: false));
        web.Start();
        await web.Working;
        Assert.Equal((WebPublishStep.NeedsTools, 0), (web.State.Step, _did.Count));
        Assert.Contains(WebTools.Size, web.State.Text, StringComparison.Ordinal);

        web.InstallAndGoOn();
        await web.Working;
        Assert.Equal(WebPublishStep.Done, web.State.Step);
        Assert.Equal(["install", "build"], _did);
    }

    [Fact]
    public async Task WithoutTheRights_TheCommandIsGiven_AndNothingTried()
    {
        using var web = Publisher(Work(tools: false, may: false));
        web.Start();
        await web.Working;
        Assert.Equal((WebPublishStep.Failed, 0), (web.State.Step, _did.Count));
        Assert.EndsWith("workload install wasm-tools", web.State.Command, StringComparison.Ordinal);

        using var failing = Publisher(Work(tools: false, install: "No space left on device"));
        failing.InstallAndGoOn();
        await failing.Working;
        Assert.Contains("No space left on device", failing.State.Text, StringComparison.Ordinal);
        Assert.NotNull(failing.State.Command);
        Assert.DoesNotContain("build", _did);
    }

    [Fact]
    public async Task WhenDotnetDoesNotSay_TheBuildDoes()
    {
        var work = Work(tools: null) with { Build = _ => Task.FromResult(new BuildResult(false, null, null, null, [BuildDiagnostic.Error("BRLB416", "tools")], TimeSpan.Zero)) };
        using var web = Publisher(work);
        web.Start();
        await web.Working;
        Assert.Equal(WebPublishStep.NeedsTools, web.State.Step);
    }

    [Fact]
    public async Task WhatTheSystemLacks_ComesBeforeTheDownload()
    {
        using var web = Publisher(Work(tools: false, missing: "Browser builds need libatomic."));
        web.Start();
        await web.Working;
        Assert.Equal((WebPublishStep.Failed, "Browser builds need libatomic."), (web.State.Step, web.State.Text));
    }

    [Fact]
    public async Task Stopped_ItLeavesTheLastZipAlone()
    {
        using var web = Publisher(Work(building: stop => Task.Delay(Timeout.Infinite, stop)));
        Directory.CreateDirectory(Path.GetDirectoryName(web.Zip)!);
        File.WriteAllText(web.Zip, "the last one");
        web.Start();
        while (web.State.Step != WebPublishStep.Building)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.NotNull(web.Status);
        web.Cancel();
        await web.Working;
        Assert.Equal((WebPublishStep.Idle, "the last one"), (web.State.Step, File.ReadAllText(web.Zip)));
    }

    [Fact]
    public void ItchsLimits_AreNamed()
    {
        List<(string, string, long)> files = [.. Enumerable.Range(0, 1001).Select(i => ($"f{i}", $"f{i}", 1L)), ("big.brlspack", "big.brlspack", WebZip.BiggestFile + 1), (new string('a', 241), "a", 1L)];
        var problems = WebZip.Problems(files);
        Assert.Equal(4, problems.Count); // no page, too many, one too big, one too long
        Assert.Contains(problems, p => p.Contains("big.brlspack", StringComparison.Ordinal));
        Assert.Contains(WebZip.Problems([("index.html", "i", WebZip.MostBytes + 1)]), p => p.Contains("500 MB", StringComparison.Ordinal));
        Assert.Empty(WebZip.Problems([("index.html", "i", 1)]));
    }

    [Theory]
    [InlineData("==workloadListJsonOutputStart==\n{\"installed\":[\"wasm-tools\"],\"updateAvailable\":[]}\n==workloadListJsonOutputEnd==", true)]
    [InlineData("==workloadListJsonOutputStart==\n{\"installed\":[],\"updateAvailable\":[{\"workloadId\":\"wasm-tools\"}]}\n==workloadListJsonOutputEnd==", false)]
    [InlineData("something else", null)]
    public void TheSdksOwnList_SaysWhetherTheToolsAreThere(string output, bool? there) => Assert.Equal(there, WebTools.Lists(output));

    [Fact]
    public void TheCommand_FitsTheSystem()
    {
        Assert.Equal("sudo /usr/bin/dotnet workload install wasm-tools", WebTools.Command("/usr/bin/dotnet", windows: false));
        Assert.Equal("& \"C:/Program Files/dotnet/dotnet.exe\" workload install wasm-tools", WebTools.Command("C:/Program Files/dotnet/dotnet.exe", windows: true));
    }
}
