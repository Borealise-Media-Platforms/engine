// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Xml.Linq;

namespace Borealise.Engine.Build.Tests;

/// <summary>A project has to open on every computer, not only on the one it was made on.</summary>
public sealed class EngineReferencesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-refs-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Write(string relative, string text)
    {
        var file = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    [Theory]
    [InlineData("C:/Users/Żaba/Borealise.Engine-1.2612.785.288-win-x64")]
    [InlineData("/home/ola/engine & tools")]
    public void AProjectOfAnOlderEngine_LosesThePathOfOneComputer_Once(string root)
    {
        root = root.Replace("&", "&amp;", StringComparison.Ordinal);
        var old = $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <RestoreAdditionalProjectSources Condition="!Exists('{root}/Borealise.Engine.sln')">{root}/Engine/Packages</RestoreAdditionalProjectSources>
              </PropertyGroup>
              <Import Project="{root}/src/Sdk/GameplayReferences.props" Condition="Exists('{root}/Borealise.Engine.sln')" />
              <ItemGroup>
                <PackageReference Include="Borealise.Engine.Sdk" Version="1.2612.785-main" ExcludeAssets="runtime" />
                <PackageReference Include="Humanizer.Core" Version="2.14.1" />
              </ItemGroup>
            </Project>
            """;
        var file = Write("Scripts/Game.Scripts.csproj", old);
        EngineReferences.Follow(_root, file);
        var text = File.ReadAllText(file);
        Assert.DoesNotContain(root, text, StringComparison.Ordinal);
        Assert.Contains("Condition=\"!Exists('$(BrlsEngineRoot)/Borealise.Engine.sln')\">$(BrlsEngineRoot)/Engine/Packages<", text, StringComparison.Ordinal);
        Assert.Contains("Include=\"Borealise.Engine.Sdk\" Version=\"$(BrlsEngineVersion)\"", text, StringComparison.Ordinal);
        Assert.Contains("Version=\"2.14.1\"", text, StringComparison.Ordinal);
        Assert.Equal("../Library/Engine.props", XDocument.Parse(text).Root!.Elements().First().Attribute("Project")!.Value);
        Assert.Equal(old, File.ReadAllText(Path.Combine(_root, "Library", "Recovery", "Before", "Scripts", "Game.Scripts.csproj")));
        Assert.Equal(EngineLocation.FindRoot().Replace('\\', '/'), XDocument.Load(Path.Combine(_root, EngineReferences.PropsFile)).Descendants("BrlsEngineRoot").Single().Value);

        var time = File.GetLastWriteTimeUtc(file);
        EngineReferences.Follow(_root, file);
        Assert.Equal(time, File.GetLastWriteTimeUtc(file)); // or every open would build the scripts again
    }

    [Theory]
    [InlineData("1.*", "1.2612.785", "1.2912.911", true)]
    [InlineData("1.*", "1.2912.911", "1.2912.911", false)]
    [InlineData("1.2612.785", "1.2612.785", "1.2912.911", false)] // asked for by name
    [InlineData("1.*", "1.2612.785", null, false)]
    public void AfterAnUpdate_AProjectThatTakesAnyEngine_LooksForItAgain(string asked, string held, string? now, bool looks)
    {
        var project = Path.Combine(_root, "Game.csproj");
        Directory.CreateDirectory(Path.Combine(_root, "obj"));
        File.WriteAllText(project, $"""<Project><ItemGroup><PackageReference Include="Borealise.Engine.Sdk" Version="{asked}" ExcludeAssets="runtime" /></ItemGroup></Project>""");
        Assert.False(EngineReferences.HoldsAnother(project, now)); // never restored
        File.WriteAllText(Path.Combine(_root, "obj", "project.assets.json"), $$"""{ "targets": { "net10.0": { "Borealise.Engine.Sdk/{{held}}": {} } } }""");
        Assert.Equal(looks, EngineReferences.HoldsAnother(project, now));
    }

    [Fact]
    public void WhatTheProjectSaysItself_Stays()
    {
        const string Own = """<Project Sdk="Microsoft.NET.Sdk"><Import Project="../../../src/Sdk/GameplayReferences.props" /></Project>""";
        var file = Write("Scripts/Own.csproj", Own);
        EngineReferences.Follow(_root, file);
        Assert.Equal(Own, File.ReadAllText(file));
        const string Finds = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><RestoreAdditionalProjectSources>$(EngineFolder)/Engine/Packages</RestoreAdditionalProjectSources></PropertyGroup><ItemGroup><PackageReference Include="Borealise.Engine.Sdk" Version="1.*" /></ItemGroup></Project>""";
        file = Write("Scripts/Finds.csproj", Finds);
        EngineReferences.Follow(_root, file);
        Assert.Equal(Finds, File.ReadAllText(file));
        var editor = Write("Editor/Game.Editor.csproj", """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><Reference Include="D:\Engine\Editor\Borealise.Engine.Editor.Extensions.dll" /></ItemGroup></Project>""");
        EngineReferences.Follow(_root, editor);
        var both = File.ReadAllText(editor);
        Assert.Contains(EngineReferences.ExtensionsFromSource, both, StringComparison.Ordinal);
        Assert.Contains(EngineReferences.ExtensionsInstalled, both, StringComparison.Ordinal);
        Assert.DoesNotContain("D:", both, StringComparison.Ordinal);
        Assert.Contains("$(BrlsEngineRoot)/Engine/Packages</RestoreAdditionalProjectSources>", both, StringComparison.Ordinal); // or an installed engine's packages are not found
        EngineReferences.Follow(_root, editor);
        Assert.Equal(both, File.ReadAllText(editor)); // once

        // made by an engine that wrote the props already, but knew one way only
        editor = Write("Editor/Newer.Editor.csproj", """<Project Sdk="Microsoft.NET.Sdk"><Import Project="../Library/Engine.props" /><ItemGroup><Reference Include="$(BrlsEngineRoot)/Editor/Borealise.Engine.Editor.Extensions.dll" Private="false" /></ItemGroup></Project>""");
        EngineReferences.Follow(_root, editor);
        Assert.Contains(EngineReferences.ExtensionsInstalled, File.ReadAllText(editor), StringComparison.Ordinal);
        Assert.DoesNotContain("Editor/Borealise.Engine.Editor.Extensions.dll", File.ReadAllText(editor), StringComparison.Ordinal);
    }

    [Fact]
    public void ABrokenScriptsProject_IsAnErrorOfTheBuild_NotTheEndOfTheEditor()
    {
        Write("Game.brlsproj", """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls", "scripts": { "project": "Scripts/Game.Scripts.csproj" } }""");
        Write("Assets/Scenes/Main.brls", "{}");
        Write("Scripts/Game.Scripts.csproj", "<Project>\n<<<<<<< HEAD\n</Project>");
        var project = ScriptProject.For(Runtime.GameProject.Load(_root))!;
        Assert.Equal("Game.Scripts", project.AssemblyName);
        var stamp = project.ComputeSourceStamp();
        Directory.Delete(Path.Combine(_root, "Scripts"), recursive: true); // another branch without scripts
        Assert.NotEqual(stamp, project.ComputeSourceStamp());
    }
}
