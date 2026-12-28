// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.InputActions;

namespace Borealise.Engine.Editor.Tests;

/// <summary>The Input tool's document: actions and their controls, undo, the file.</summary>
public sealed class InputMapDocumentTests : IDisposable
{
    private readonly string _project = Directory.CreateTempSubdirectory("brls-input-").FullName;

    public void Dispose() => Directory.Delete(_project, recursive: true);

    [Fact]
    public void Actions_AreAddedRenamedAndGivenControls_EachAStepOfUndo()
    {
        var document = new InputMapDocument(_project);
        var jump = document.Add("action", InputActionKind.Button);
        document.Commit();
        Assert.Equal("action2", document.Add("action", InputActionKind.Button).Name);
        document.Commit();
        Assert.False(document.Rename(jump, "action2") || document.Rename(jump, " "));
        Assert.True(document.Rename(jump, " jump "));
        var key = new InputBindingSet(InputBindingShape.One);
        jump.Bindings.Add(key);
        InputMapDocument.SetControl(key, 0, "keyboard", "Space");
        document.Commit();
        Assert.Contains("keyboard/Space", document.Committed, StringComparison.Ordinal);

        document.Undo();
        Assert.Equal(["action", "action2"], document.Map.Actions.Select(a => a.Name));
        document.Redo();
        Assert.Equal("keyboard/Space", document.Find("jump")!.Bindings[0].Controls[0]);

        InputMapDocument.SetKind(document.Find("jump")!, InputActionKind.Axis);
        Assert.Single(document.Find("jump")!.Bindings);
        InputMapDocument.SetKind(document.Find("jump")!, InputActionKind.Vector);
        document.Find("jump")!.Bindings.Add(new InputBindingSet(InputBindingShape.Directions));
        InputMapDocument.SetKind(document.Find("jump")!, InputActionKind.Button);
        Assert.Single(document.Find("jump")!.Bindings); // four directions are no button
    }

    [Fact]
    public void AStick_IsPutInWhole()
    {
        var stick = new InputBindingSet(InputBindingShape.Stick);
        InputMapDocument.SetControl(stick, 0, "gamepad", "A");
        Assert.Equal(["", ""], stick.Controls);
        InputMapDocument.SetControl(stick, 0, "gamepad", "RightY");
        Assert.Equal(["gamepad/RightX", "gamepad/RightY"], stick.Controls);
    }

    [Fact]
    public void TheFile_IsMadeByTheFirstSave_AndReadAgain()
    {
        var document = new InputMapDocument(_project);
        document.AddUsual();
        document.AddUsual();
        document.Commit();
        Assert.Empty(document.Map.Problems());
        Assert.True(document.IsDirty && !File.Exists(document.FullPath));
        document.Save();
        Assert.False(document.IsDirty);
        Assert.Equal(["move", "jump", "interact", "pause"], new InputMapDocument(_project).Map.Actions.Select(a => a.Name));

        File.WriteAllText(document.FullPath, """{ "actions": [ { "name": "dash" } ] }""");
        Assert.Equal(OutsideChange.Reloaded, document.CheckDisk());
        Assert.Equal("dash", document.Map.Actions.Single().Name);
    }
}
