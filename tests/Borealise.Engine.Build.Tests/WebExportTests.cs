// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Xml.Linq;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

public sealed class WebExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "brls-web-" + Guid.NewGuid().ToString("N"));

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
    public void WhatALinuxSystemLacks_IsSaidBeforeTheBuild()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "python3"), "");
        Assert.Null(WebExport.MissingOnLinux(_ => true, $"/nowhere{Path.PathSeparator}{_root}"));
        Assert.Contains("libatomic1", WebExport.MissingOnLinux(library => library != "libatomic.so.1", _root), StringComparison.Ordinal);
        Assert.Contains("Python 3", WebExport.MissingOnLinux(_ => true, "/nowhere"), StringComparison.Ordinal);
    }

    [Fact]
    public void MissingWasmTools_AreNamed_WithTheCommandThatGetsThem()
    {
        Assert.True(WebExport.NeedsWasmTools("x.csproj : error NETSDK1147: To build this project, the following workloads must be installed: wasm-tools"));
        Assert.False(WebExport.NeedsWasmTools("error CS1002: ; expected"));
        Assert.Contains("/home/me/.dotnet/dotnet workload install wasm-tools", WebExport.WasmToolsHint("/home/me/.dotnet/dotnet"), StringComparison.Ordinal);
        Assert.Contains("\"C:/Program Files/dotnet/dotnet.exe\" workload", WebExport.WasmToolsHint("C:/Program Files/dotnet/dotnet.exe"), StringComparison.Ordinal);
    }

    [Fact]
    public void BrowserBootstrap_PlaysAudioSilently_CompilesTheGameIn_AndIsNotNativeAot()
    {
        var resolution = Resolve(ProjectProfile.TwoD, new Dictionary<string, IReadOnlyList<string>> { ["audio"] = ["AudioSource in Scenes/Main.brls"] });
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
        var threeD = WebExport.CheckModules(Resolve(ProjectProfile.ThreeD, new Dictionary<string, IReadOnlyList<string>> { ["world.3d"] = ["MeshRenderer in Scenes/Main.brls"], ["terrain"] = ["WorldTerrain in Scenes/Main.brls"] })).ToList(); // a module is in once the game uses it
        var twoD = WebExport.CheckModules(Resolve(ProjectProfile.TwoD, new Dictionary<string, IReadOnlyList<string>>()));

        var only = Assert.Single(threeD); // 3D itself runs on WebGL 2
        Assert.True(only.Code == "BRLB125" && only.Message.Contains("'terrain'", StringComparison.Ordinal));
        Assert.Empty(twoD);
    }

    [Fact]
    public void HideBuildPaths_LeavesFileNames_AndPacksAgain()
    {
        var script = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "_framework")).FullName, "dotnet.native.abc.js");
        File.WriteAllText(script, "// include: /home/me/my sdk/es6/runtime.js\nrun('/home/web');\n// end include: C:\\Users\\me\\runtime.js\n// include: polyfill/atob.js\n");
        File.WriteAllText(script + ".br", "old");

        WebExport.HideBuildPaths(_root);

        const string Clean = "// include: runtime.js\nrun('/home/web');\n// end include: runtime.js\n// include: polyfill/atob.js\n";
        Assert.Equal(Clean, File.ReadAllText(script));
        using var packed = new System.IO.Compression.BrotliStream(File.OpenRead(script + ".br"), System.IO.Compression.CompressionMode.Decompress);
        using var text = new StreamReader(packed);
        Assert.Equal(Clean, text.ReadToEnd());
        Assert.False(File.Exists(script + ".gz")); // there was none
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

        Assert.Equal(["BRLB521", "BRLB522"], diagnostics.Select(d => d.Code).Order(StringComparer.Ordinal));
        Assert.Contains(diagnostics, d => d.Message.Contains("brls.<hash>.js", StringComparison.Ordinal));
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
        Assert.Equal("BRLB523", Assert.Single(diagnostics).Code);
    }

    [Fact]
    public void DressPage_GivesTheStartPageTheGamesNameColoursAndLogo()
    {
        var root = Path.Combine(_root, "Dressed");
        var site = Path.Combine(_root, "dressed-site");
        Directory.CreateDirectory(Path.Combine(root, "Assets", "Brand"));
        Directory.CreateDirectory(site);
        File.WriteAllText(Path.Combine(root, "Assets", "Brand", "Logo.svg"), "<svg/>");
        File.WriteAllText(Path.Combine(root, "Assets", "Main.brls"), "{}");
        File.WriteAllText(Path.Combine(root, "Game.brlsproj"), """
            { "schemaVersion": 2, "name": "Cats & Dogs", "profile": "2d", "startupScene": "Main.brls",
              "loadingScreen": { "credits": "Ola & <Kot>", "logo": "Brand/Logo.svg", "background": { "r": 0, "g": 0, "b": 1, "a": 1 }, "accent": { "r": 1, "g": 0, "b": 0, "a": 1 },
                "webNotice": { "pl": "Uważaj & graj", "en": "Take care" } } }
            """);
        var source = Path.Combine(AppContext.BaseDirectory, "index.html");
        File.Copy(source, Path.Combine(site, "index.html"));
        File.WriteAllText(Path.Combine(site, "index.html.br"), "the undressed page, packed");

        Directory.CreateDirectory(Path.Combine(site, "_framework"));
        foreach (var script in new[] { "dotnet.js", "dotnet.js.br", "dotnet.native.abcdefghij.js", "dotnet.runtime.abcdefghij.js", "dotnet.native.abcdefghij.wasm" })
        {
            File.WriteAllText(Path.Combine(site, "_framework", script), script);
        }

        WebExport.DressPage(GameProject.Load(root), site, "Cats_Data");

        var page = File.ReadAllText(Path.Combine(site, "index.html"));
        Assert.Contains("<title>Cats &amp; Dogs</title>", page, StringComparison.Ordinal);
        Assert.Contains("--brls-background: #0000FF;", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("--brls-accent: #FF0000;", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("src=\"loading-logo.svg\"", page, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(site, "loading-logo.svg")));
        Assert.False(File.Exists(Path.Combine(site, "index.html.br")));
        Assert.Contains("data-en=\"Take care\" data-pl=\"Uważaj &amp; graj\"", page, StringComparison.Ordinal);
        Assert.Contains($"<p>Ola &amp; &lt;Kot&gt;</p><b>Made with Borealise.Engine</b><br><b>{EngineCredits.Line}</b><br>{EngineCredits.Origin}<br><a href=\"https://borealise.app/engine/?ref=game\" target=\"_blank\" rel=\"noopener noreferrer\">borealise.app/engine</a></footer>", page, StringComparison.Ordinal);
        Assert.Matches("<html lang=\"en\" data-content=\"Cats_Data/\" data-build=\"[0-9a-f]{10}\">", page);
        Assert.Equal(3, page.Split("rel=\"modulepreload\"").Length - 1); // the runtime's scripts, not their packed copies
    }
}
