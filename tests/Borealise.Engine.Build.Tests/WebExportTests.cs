// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-04.

using System.Xml.Linq;
using Borealise.Engine.Modules;

namespace Borealise.Engine.Build.Tests;

public sealed class WebExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mnvt-web-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static ModuleResolution Resolve(ProjectProfile profile, IReadOnlyDictionary<string, IReadOnlyList<string>> usage) =>
        ModuleResolver.Resolve(ModuleCatalog.Builtin, profile, usage: usage);

    [Fact]
    public void BrowserBootstrap_PlaysAudioSilently_CompilesTheGameIn_AndIsNotNativeAot()
    {
        var resolution = Resolve(ProjectProfile.TwoD, new Dictionary<string, IReadOnlyList<string>> { ["audio"] = ["AudioSource in Scenes/Main.mnvt"] });
        var source = ModuleBootstrap.Source(resolution, browser: true);
        var aot = new AotInput("// components", @"C:\Work\Game.Scripts.dll", ["Borealise.Engine.Audio", "Borealise.Engine.Audio.OpenAL", "Borealise.Engine.Graphics.Vulkan", "Newtonsoft.Json"], NativeAot: false);
        var props = XDocument.Parse(ModuleBootstrap.Props(resolution, @"C:\Work\ModuleBootstrap.g.cs", aot, @"C:\Work\GameComponents.g.cs", browser: true));

        Assert.Contains("new global::Borealise.Engine.AudioModule(global::Borealise.Engine.WebHost.WebAudioOutput.CreateDevice, logger)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("OpenAL", source, StringComparison.Ordinal);
        Assert.DoesNotContain(props.Descendants("ProjectReference"), r => ((string)r.Attribute("Include")!).Contains("OpenAL", StringComparison.Ordinal));
        Assert.Contains(props.Descendants("ProjectReference"), r => ((string)r.Attribute("Include")!).Contains("Borealise.Engine.Audio.Voice", StringComparison.Ordinal));
        Assert.Equal(["Borealise.Engine.Audio", "Newtonsoft.Json"], props.Descendants("TrimmerRootAssembly").Select(r => (string)r.Attribute("Include")!));
        Assert.Contains(props.Descendants("Compile"), c => (string?)c.Attribute("Remove") == "GameComponents.cs");
        Assert.Empty(props.Descendants("PublishAot"));
        Assert.Equal("false", props.Descendants("TreatWarningsAsErrors").Single().Value);
    }

    [Fact]
    public void CheckModules_RejectsWhatABrowserCannotRun()
    {
        var threeD = WebExport.CheckModules(Resolve(ProjectProfile.ThreeD, new Dictionary<string, IReadOnlyList<string>> { ["world.3d"] = ["MeshRenderer in Scenes/Main.mnvt"] })).ToList(); // a module is in once the game uses it
        var twoD = WebExport.CheckModules(Resolve(ProjectProfile.TwoD, new Dictionary<string, IReadOnlyList<string>>()));

        Assert.Contains(threeD, d => d.Code == "MNVB125" && d.Message.Contains("'world.3d'", StringComparison.Ordinal));
        Assert.Empty(twoD);
    }

    [Fact]
    public void ValidateSite_ReportsMissingFilesAndDesktopCode()
    {
        Directory.CreateDirectory(Path.Combine(_root, "_framework"));
        foreach (var file in new[] { "index.html", "_framework/dotnet.js" })
        {
            File.WriteAllText(Path.Combine(_root, file), "");
        }

        File.WriteAllText(Path.Combine(_root, "_framework", "Borealise.Engine.DebugUI.abc123.wasm"), "");
        File.WriteAllText(Path.Combine(_root, "_framework", "Borealise.Engine.Core.abc123.wasm"), "");
        var diagnostics = new List<BuildDiagnostic>();

        WebExport.ValidateSite(_root, diagnostics);

        Assert.Equal(["MNVB521", "MNVB522"], diagnostics.Select(d => d.Code).Order(StringComparer.Ordinal));
        Assert.Contains(diagnostics, d => d.Message.Contains("mnvt.<hash>.js", StringComparison.Ordinal));
        Assert.Contains(diagnostics, d => d.Message.Contains("Borealise.Engine.DebugUI", StringComparison.Ordinal));
    }

    [Fact]
    public void CopyGameSite_AddsTheGamesFiles_ButNeverReplacesTheHosts()
    {
        var project = Path.Combine(_root, "Game");
        var site = Path.Combine(_root, "site");
        Directory.CreateDirectory(Path.Combine(project, "Web", "img"));
        Directory.CreateDirectory(site);
        File.WriteAllText(Path.Combine(project, "Web", "404.html"), "lost");
        File.WriteAllText(Path.Combine(project, "Web", "img", "logo.svg"), "<svg/>");
        File.WriteAllText(Path.Combine(project, "Web", "index.html"), "mine");
        File.WriteAllText(Path.Combine(site, "index.html"), "host");
        var diagnostics = new List<BuildDiagnostic>();

        WebExport.CopyGameSite(project, site, diagnostics);

        Assert.Equal("lost", File.ReadAllText(Path.Combine(site, "404.html")));
        Assert.True(File.Exists(Path.Combine(site, "img", "logo.svg")));
        Assert.Equal("host", File.ReadAllText(Path.Combine(site, "index.html")));
        Assert.Equal("MNVB523", Assert.Single(diagnostics).Code);
    }
}
