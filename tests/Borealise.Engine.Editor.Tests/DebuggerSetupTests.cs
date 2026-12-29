// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Newtonsoft.Json.Linq;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class DebuggerSetupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-debug-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Put(string text)
    {
        var file = DebuggerSetup.FileOf(_root);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    private string[] Names() => [.. JObject.Parse(File.ReadAllText(DebuggerSetup.FileOf(_root)))["configurations"]!.Select(c => (string)c["name"]!)];

    [Fact]
    public void TheEntry_IsAddedOnce_BesideOthers()
    {
        Assert.Null(DebuggerSetup.Write(_root));
        Assert.Equal([DebuggerSetup.EntryName], Names());

        Put("""{ "version": "0.2.0", "inputs": [], "configurations": [ { "name": "Mine", "type": "node" } ] }""");
        Assert.Null(DebuggerSetup.Write(_root));
        Assert.Null(DebuggerSetup.Write(_root));
        Assert.Equal(["Mine", DebuggerSetup.EntryName], Names());
        Assert.NotNull(JObject.Parse(File.ReadAllText(DebuggerSetup.FileOf(_root)))["inputs"]);
    }

    [Theory]
    [InlineData("""{ /* my notes */ "configurations": [] }""")]
    [InlineData("""{ "configurations": """)]
    [InlineData("""{ "configurations": 3 }""")]
    public void AFileThatWouldLoseSomething_StaysAsItIs(string text)
    {
        var file = Put(text);
        Assert.Contains("coreclr", DebuggerSetup.Write(_root), StringComparison.Ordinal); // to be put in by hand
        Assert.Equal(text, File.ReadAllText(file));
    }
}
