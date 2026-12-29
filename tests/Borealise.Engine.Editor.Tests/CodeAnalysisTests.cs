// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class CodeAnalysisTests
{
    private const string Hero = "using Borealise.Engine;\n\nnamespace Moss;\n\npublic sealed class Hero : Component\n{\n    [Range(0, 9), Header(\"Speed\")] public float Speed = 1f;\n\n    public override void Update()\n    {\n        BODY\n    }\n}\n";
    private static readonly ScriptText Gate = new("/p/Gate.cs", "namespace Moss;\n\npublic class Gate\n{\n    public Gate(int size) { }\n\n    public void Open(float speed) { }\n}\n");

    public CodeAnalysisTests() => Assert.True(SdkCompiler.IsAvailable); // asking also makes the compiler findable, whichever test comes first

    private static string Script(string body) => Hero.Replace("BODY", body, StringComparison.Ordinal);

    private static IReadOnlyList<CodeError> Errors(string text, params ScriptText[] others)
    {
        return CodeAnalysis.Errors(text, "/p/Hero.cs", others, CodeCompletionTests.References, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheErrorsOfTheTextAreFound_AndOnlyOfThisFile()
    {
        Assert.Empty(Errors(Script("new Gate(2).Open(Speed);"), Gate));
        Assert.Empty(Errors(Script(""), new ScriptText("/p/Broken.cs", "class {")));

        var text = Script("Spead = 2f;");
        var error = Assert.Single(Errors(text));
        Assert.Equal(("CS0103", 11, 9, "Spead"), (error.Code, error.Line, error.Column, text.Substring(error.From, error.Length)));
        Assert.Contains(Errors(Script("Speed = 2f")), e => e.Code == "CS1002");
    }

    [Fact]
    public void WhatTheBuildDidNotMind_IsNotAnError()
    {
        var before = Errors(Script("Package.Thing.Do();"));
        var now = Errors(Script("var more = 1; Package.Thing.Do(); Spead = more;"));
        Assert.NotEmpty(before);
        Assert.Equal(["CS0103"], CodeAnalysis.Without(now, before).Where(e => e.Message.Contains("Spead", StringComparison.Ordinal)).Select(e => e.Code));
        Assert.DoesNotContain(CodeAnalysis.Without(now, before), e => e.Message.Contains("Package", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("new Ga$te(2);", "/p/Gate.cs", "Gate(int")]
    [InlineData("Gate$ a = null!;", "/p/Gate.cs", "Gate\n")]
    [InlineData("new Gate(2).Op$en(1f);", "/p/Gate.cs", "Open(")]
    [InlineData("Speed$ = 2f;", "/p/Hero.cs", "Speed = 1f")]
    [InlineData("var near = 1; near$++;", "/p/Hero.cs", "near = 1")]
    public void ANameIsFollowedToItsDeclaration(string body, string file, string there)
    {
        var marked = Script(body);
        var at = marked.IndexOf('$', StringComparison.Ordinal);
        var text = marked.Remove(at, 1);
        var found = CodeAnalysis.Declaration(text, at, "/p/Hero.cs", [Gate], CodeCompletionTests.References, TestContext.Current.CancellationToken)!;
        Assert.Equal(file, found.File);
        Assert.StartsWith(there, (file == Gate.Path ? Gate.Text : text)[found.Offset..], StringComparison.Ordinal);
    }

    [Fact]
    public void WhatIsOfTheEngine_SaysSo()
    {
        var text = Script("Transform.Position = default;");
        var found = CodeAnalysis.Declaration(text, text.IndexOf("Position", StringComparison.Ordinal) + 2, "/p/Hero.cs", [], CodeCompletionTests.References, TestContext.Current.CancellationToken)!;
        Assert.Equal((null, "Position", "Borealise.Engine.Scenes"), (found.File, found.Name, found.Assembly));
        Assert.Null(CodeAnalysis.Declaration(text, text.IndexOf('{', StringComparison.Ordinal), "/p/Hero.cs", [], CodeCompletionTests.References, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Searching_KnowsCaseAndWholeWords()
    {
        const string text = "Speed speed speedy _speed (speed)";
        Assert.Equal([0, 6, 12, 20, 27], new TextQuery("speed").In(text));
        Assert.Equal([6, 12, 20, 27], new TextQuery("speed", MatchCase: true).In(text));
        Assert.Equal([0, 6, 27], new TextQuery("speed", WholeWord: true).In(text));
        Assert.Equal([26], new TextQuery("(speed", WholeWord: true).In(text));
        Assert.Empty(new TextQuery("").In(text));
        Assert.Equal([0, 2], new TextQuery("aa").In("aaaa"));
        Assert.Equal(("a.a.", 2), new TextQuery("bb").Replace("abbabb", "."));

        int[] found = [5, 10, 20];
        Assert.Equal((1, 0, 0), (TextQuery.Next(found, 6, false), TextQuery.Next(found, 21, false), TextQuery.Next(found, 5, false)));
        Assert.Equal((0, 2, 1), (TextQuery.Next(found, 10, true), TextQuery.Next(found, 5, true), TextQuery.Next(found, 20, true)));
        Assert.Equal(-1, TextQuery.Next([], 0, false));
    }

    [Fact]
    public void TheBuildsWarningsAreAdded_WhenTheyAreAboutThisText()
    {
        Shell.Code.CodeProblem error = new(3, 1, true, "CS1: x", 10, 2), same = new(3, 1, true, "CS1: x"), warning = new(1, 1, false, "CS2: y");
        Assert.Equal([warning, error], Shell.Code.CodeDocumentView.WithBuild([error], [same, warning], live: true, old: false));
        Assert.Equal([error], Shell.Code.CodeDocumentView.WithBuild([error], [same, warning], live: true, old: true));
        Assert.Equal([same, warning], Shell.Code.CodeDocumentView.WithBuild([], [same, warning], live: false, old: true));
    }
}
