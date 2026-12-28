// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class SyntaxHighlighterTests
{
    /// <summary>The coloured words of one line as (text, class), plain text left out.</summary>
    private static List<(string Text, TokenClass Class)> Tokens(HighlightedText highlighted, int line)
    {
        var text = highlighted.Line(line);
        return [.. highlighted.Segments(line).Where(s => s.Class != TokenClass.Plain).Select(s => (text.Substring(s.Column, s.Length), s.Class))];
    }

    [Fact]
    public void CSharp_KeywordsTypesCallsStringsNumbersAndComments()
    {
        var code = SyntaxHighlighter.Highlight("public sealed class Player : Component // the hero\n{\n    if (Input.GetKeyDown(Key.Space)) { speed = 4.5f; Log.Info($\"jump {speed}\"); }\n}", ScriptLanguage.CSharp);
        Assert.Equal(4, code.LineCount);
        Assert.Equal(
            [("public", TokenClass.Keyword), ("sealed", TokenClass.Keyword), ("class", TokenClass.Keyword), ("Player", TokenClass.Type), ("Component", TokenClass.Type), ("// the hero", TokenClass.Comment)],
            Tokens(code, 0));
        Assert.Equal(
            [("if", TokenClass.Control), ("Input", TokenClass.Type), ("GetKeyDown", TokenClass.Function), ("Key", TokenClass.Type), ("Space", TokenClass.Type),
             ("speed", TokenClass.Variable), ("4.5f", TokenClass.Number), ("Log", TokenClass.Type), ("Info", TokenClass.Function), ("$\"jump {speed}\"", TokenClass.String)],
            Tokens(code, 2));
    }

    [Fact]
    public void CSharp_MultiLineCommentsAndStrings_ColourEveryLineTheyCover()
    {
        var code = SyntaxHighlighter.Highlight("/* one\ntwo */ int x;\nvar s = @\"a\n\"\"b\"\"\";\n#if DEBUG\nvar r = \"\"\"\nraw \" text\n\"\"\";", ScriptLanguage.CSharp);
        Assert.Equal([("/* one", TokenClass.Comment)], Tokens(code, 0));
        Assert.Equal([("two */", TokenClass.Comment), ("int", TokenClass.Keyword), ("x", TokenClass.Variable)], Tokens(code, 1));
        Assert.Equal(("@\"a", TokenClass.String), Tokens(code, 2)[^1]);
        Assert.Equal([("\"\"b\"\"\"", TokenClass.String)], Tokens(code, 3)); // a verbatim string's "" does not end it
        Assert.Equal([("#if DEBUG", TokenClass.Preprocessor)], Tokens(code, 4));
        Assert.Equal([("raw \" text", TokenClass.String)], Tokens(code, 6)); // inside a raw string a single quote is text
    }

    [Fact]
    public void Generic_Calls_AreFunctions_ButComparisonsAreNot()
    {
        var code = SyntaxHighlighter.Highlight("var b = GetComponent<Rigidbody2D>(); if (a < b) {}", ScriptLanguage.CSharp);
        var tokens = Tokens(code, 0);
        Assert.Contains(("GetComponent", TokenClass.Function), tokens);
        Assert.Contains(("a", TokenClass.Variable), tokens);
    }

    [Fact]
    public void Brlss_UsesItsOwnKeywords_AndColoursNamespacesAsTypes()
    {
        var code = SyntaxHighlighter.Highlight("mission intro {\n  on start { wait 2; audio.play(\"Door\") } // go\n}", ScriptLanguage.Brlss);
        Assert.Equal([("mission", TokenClass.Keyword), ("intro", TokenClass.Variable)], Tokens(code, 0));
        Assert.Equal(
            [("on", TokenClass.Keyword), ("start", TokenClass.Variable), ("wait", TokenClass.Control), ("2", TokenClass.Number), ("audio", TokenClass.Type), ("play", TokenClass.Function), ("\"Door\"", TokenClass.String), ("// go", TokenClass.Comment)],
            Tokens(code, 1));
    }

    [Fact]
    public void Segments_CoverEachLineExactly()
    {
        const string Text = "int a = 1; // x\r\n\nstring b = \"q\";";
        var code = SyntaxHighlighter.Highlight(Text, ScriptLanguage.CSharp);
        for (var i = 0; i < code.LineCount; i++)
        {
            var line = code.Line(i);
            Assert.Equal(line, string.Concat(code.Segments(i).Select(s => line.Substring(s.Column, s.Length))));
        }

        Assert.Equal("int a = 1; // x", code.Line(0)); // \r is not part of the line
        Assert.Equal(ScriptLanguage.Brlss, SyntaxHighlighter.LanguageOf("Missions/intro.BRLSS"));
        Assert.Null(SyntaxHighlighter.LanguageOf("readme.txt"));
    }
}

public sealed class ExternalEditorTests
{
    [Fact]
    public void VisualStudioCode_OpensTheProjectFolder_AtTheFileAndLine()
    {
        var code = Path.Combine(Path.GetTempPath(), "brls-test-code-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(code, []);
        try
        {
            var start = ExternalEditor.Command(new EditorPreferences { ExternalEditor = ExternalEditorKind.VisualStudioCode }, @"C:\Game\Scripts\Player.cs", 12, 5, @"C:\Game", () => code);
            Assert.Equal(code, start.FileName);
            Assert.Equal([@"C:\Game", "--goto", @"C:\Game\Scripts\Player.cs:12:5"], start.ArgumentList);
            Assert.False(start.UseShellExecute);
        }
        finally
        {
            File.Delete(code);
        }

        Assert.Throws<InvalidOperationException>(() => ExternalEditor.Command(new EditorPreferences { ExternalEditor = ExternalEditorKind.VisualStudioCode }, "a.cs", 1, 1, "C:\\Game", () => null));
    }

    [Fact]
    public void CustomEditors_GetTheirArgumentTemplateFilledIn()
    {
        var preferences = new EditorPreferences { ExternalEditor = ExternalEditorKind.Custom, CustomEditorPath = @"C:\Tools\npp.exe", CustomEditorArguments = "\"{file}\" -n{line} -c{column} -project \"{project}\"" };
        var start = ExternalEditor.Command(preferences, @"C:\Game\Missions\a.brlss", 3, 0, @"C:\Game");
        Assert.Equal(@"C:\Tools\npp.exe", start.FileName);
        Assert.Equal("\"C:\\Game\\Missions\\a.brlss\" -n3 -c1 -project \"C:\\Game\"", start.Arguments); // columns below 1 become 1
        Assert.Throws<InvalidOperationException>(() => ExternalEditor.Command(new EditorPreferences { ExternalEditor = ExternalEditorKind.Custom }, "a.cs", 1, 1, "C:\\Game"));
        Assert.True(ExternalEditor.Command(new EditorPreferences(), "a.cs", 1, 1, "C:\\Game").UseShellExecute); // the system default
    }

    [Fact]
    public void Preferences_RoundTrip_AndADamagedFileGivesDefaults()
    {
        var file = Path.Combine(Path.GetTempPath(), "brls-test-prefs-" + Guid.NewGuid().ToString("N"), "editor-preferences.json");
        try
        {
            var written = new EditorPreferences { ExternalEditor = ExternalEditorKind.VisualStudioCode, OpenScriptsExternally = true, VisualStudioCodePath = @"D:\Code\Code.exe" };
            (written.Tool("Tile Set").OwnWindow, written.Tool("Tile Set").X) = (true, -300); // on a screen to the left
            written.Save(file);
            var loaded = EditorPreferences.Load(file);
            Assert.Equal((ExternalEditorKind.VisualStudioCode, true, @"D:\Code\Code.exe"), (loaded.ExternalEditor, loaded.OpenScriptsExternally, loaded.VisualStudioCodePath));
            Assert.Equal((true, -300, false), (loaded.Tool("Tile Set").OwnWindow, loaded.Tool("Tile Set").X, loaded.Tool("Animator").OwnWindow));
            File.WriteAllText(file, "{ not json");
            Assert.Equal(ExternalEditorKind.SystemDefault, EditorPreferences.Load(file).ExternalEditor);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void Preferences_WrittenByHand_StayUsable()
    {
        var file = Path.Combine(Path.GetTempPath(), "brls-test-prefs-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, """{ "FrameRate": 1, "BackgroundFrameRate": -5, "UndoSteps": 0, "RecoverySeconds": 0, "Scene": { "ZoomSpeed": 0, "MoveStep": -1 }, "Code": null }""");
            var loaded = EditorPreferences.Load(file);
            Assert.Equal((15, 0, 10, 10), (loaded.FrameRate, loaded.BackgroundFrameRate, loaded.UndoSteps, loaded.RecoverySeconds));
            Assert.Equal((0.1f, 0.01f, 15f), (loaded.Scene.ZoomSpeed, loaded.Scene.MoveStep, loaded.Scene.RotateStep));
            Assert.Equal((13, true), (loaded.Code.FontSize, loaded.Code.LineNumbers));
            Assert.True(loaded.CompileOnSave); // what an older file does not have keeps its default
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(0, 15, true, false, 0)]
    [InlineData(0, 15, false, false, 15)]
    [InlineData(0, 15, false, true, 0)] // a game being played keeps its pace
    [InlineData(60, 0, false, false, 60)]
    [InlineData(30, 60, false, false, 30)] // never more in the background than in front
    public void FewerPictures_WhileAnotherProgramIsInFront(int front, int background, bool inFront, bool playing, int expected) =>
        Assert.Equal(expected, new EditorPreferences { FrameRate = front, BackgroundFrameRate = background }.FramesNow(inFront, playing));

    [Fact]
    public void Wheel_GoesTheUsersWayAndSpeed() =>
        Assert.Equal((1f, -2f), (new ScenePreferences().Wheel(1f), new ScenePreferences { ZoomSpeed = 2f, InvertWheel = true }.Wheel(1f)));

    [Fact]
    public void FewerUndoSteps_ForgetTheOldest()
    {
        var value = 0;
        var history = new UndoHistory(() => value.ToString(System.Globalization.CultureInfo.InvariantCulture), text => value = int.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
        history.Reset();
        void Change()
        {
            value++;
            history.MarkChanged("Change");
            history.Commit();
        }

        for (var i = 0; i < 20; i++)
        {
            Change();
        }

        history.Capacity = 10;
        Change();
        Assert.Equal(10, history.Count);
        while (history.Undo())
        {
        }

        Assert.Equal(11, value);
    }
}
