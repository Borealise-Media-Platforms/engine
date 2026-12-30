// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class CodeCompletionTests
{
    internal static readonly string[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(f => Path.GetFileName(f) is var name && (name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("Borealise.Engine.", StringComparison.Ordinal))),
    ];

    [Fact]
    public void ACompilerForANewerDotnet_IsLeftAlone()
    {
        var root = Directory.CreateTempSubdirectory("brls-sdks-").FullName;
        try
        {
            foreach (var (sdk, tfm) in new[] { ("9.0.300", "net9.0"), ("10.0.301", "net10.0"), ("11.0.100", "net11.0") })
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, "sdk", sdk, "Roslyn", "bincore")).FullName;
                File.WriteAllText(Path.Combine(folder, "Microsoft.CodeAnalysis.CSharp.dll"), "");
                File.WriteAllText(Path.Combine(folder, "csc.runtimeconfig.json"), $$"""{ "runtimeOptions": { "tfm": "{{tfm}}" } }""");
            }

            var dotnet = Path.Combine(root, "dotnet");
            File.WriteAllText(dotnet, "");
            Assert.Contains("10.0.301", SdkCompiler.Find(dotnet, new Version(10, 0, 9)), StringComparison.Ordinal);
            Assert.Contains("11.0.100", SdkCompiler.Find(dotnet, new Version(11, 0)), StringComparison.Ordinal);
            Assert.Null(SdkCompiler.Find(dotnet, new Version(8, 0)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static CodeChoices At(string marked, params string[] others)
    {
        Assert.True(SdkCompiler.IsAvailable, "Tests run with the .NET SDK, so its compiler has to be found.");
        var at = marked.IndexOf('$', StringComparison.Ordinal);
        return CodeCompletion.Complete(marked.Remove(at, 1), at, others.Select((t, i) => new ScriptText($"{i}.cs", t)), References);
    }

    private static string Script(string body) => $"using Borealise.Engine;\nusing Borealise.Engine.Mathematics;\n\nnamespace Moss;\n\npublic sealed class Hero : Component\n{{\n    public float Speed = 1f;\n{body}\n}}\n";

    [Fact]
    public void AfterADot_TheMembersAreOffered()
    {
        var names = At(Script("    void Go() { Transform.Pos$ }"));
        Assert.Contains(names.Choices, c => c is { Name: "Position", Kind: "property", Assembly: "Borealise.Engine.Scenes" } && c.Id.EndsWith("Transform.Position", StringComparison.Ordinal));
        Assert.DoesNotContain(names.Choices, c => c.Name is "Equals" or "for");
        Assert.Equal("Pos", Script("    void Go() { Transform.Pos$ }")[names.From..(names.From + 3)]);

        var statics = At(Script("    void Go() { Vector2.$ }")).Choices;
        Assert.Contains(statics, c => c.Name == "Zero");
        Assert.DoesNotContain(statics, c => c.Name == "Magnitude");
        Assert.Contains(At(Script("    void Go() { GameObject?.$ }")).Choices, c => c.Name == "Name");
        Assert.Contains(At(Script("    void Go(List<int> all) { all.$ }")).Choices, c => c.Name == "Where"); // Linq, from the implicit usings
    }

    [Fact]
    public void WithoutADot_NamesInReachAndKeywordsAre()
    {
        var found = At(Script("    void Go() { var near = 1; $ }"), "namespace Moss; /// <summary>Opens for heroes.</summary>\npublic class Gate { }").Choices;
        foreach (var name in new[] { "Speed", "near", "Transform", "Vector2", "Gate", "foreach", "GetComponent" })
        {
            Assert.Contains(found, c => c.Name == name);
        }

        Assert.Equal("Opens for heroes.", found.Single(c => c.Name == "Gate").About);
        Assert.Empty(At(Script("    // so $")).Choices);
        Assert.Empty(At(Script("    string A = \"so $\";")).Choices);
        Assert.Empty(At(Script("    float A = 1$")).Choices);
    }

    [Theory]
    [InlineData("    public override $")]
    [InlineData("    public override void $")]
    [InlineData("    public override Up$")]
    public void AfterOverride_TheEventsAreWrittenWhole(string line)
    {
        var script = Script("    public override void Start() { }\n" + line);
        var found = At(script);
        var update = found.Choices.Single(c => c.Name == "Update");
        Assert.Equal("void Update()\n    {\n        |\n    }", update.Insert);
        Assert.DoesNotContain(found.Choices, c => c.Name == "Start");
        Assert.EndsWith("override ", script[..found.From], StringComparison.Ordinal);
    }
}
