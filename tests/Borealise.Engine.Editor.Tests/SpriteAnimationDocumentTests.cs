// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public sealed class SpriteAnimationDocumentTests : IDisposable
{
    private static readonly Guid Sheet = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private readonly string _file = Path.Combine(Directory.CreateTempSubdirectory("brls-anim-").FullName, "Walk.brlsanim");

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_file)!, recursive: true);

    private SpriteAnimationDocument New()
    {
        File.WriteAllText(_file, SpriteAnimationDocument.NewJson(new SheetGrid(Sheet, 16, 8, 4)));
        return new SpriteAnimationDocument(_file);
    }

    private static string Order(SpriteAnimationDocument document) => string.Join(' ', document.Frames.Select(f => f.Cell));

    [Fact]
    public void Frames_ArePutInMovedAndTakenOut_OneStepBackEach()
    {
        var document = New();
        Assert.Null(document.Clip); // a clip needs a frame
        Assert.NotEmpty(document.Problems);
        document.Insert(0, [0, 1, 2, 3]);
        document.Commit();
        Assert.Equal(4, document.Clip!.Frames.Count);

        Assert.Equal(2, document.Move([0, 1], 4));
        document.Commit();
        Assert.Equal("2 3 0 1", Order(document));
        Assert.Equal(1, document.Move([3, 0], 2)); // around the place they go to
        document.Commit();
        Assert.Equal("3 2 1 0", Order(document));
        Assert.Equal(2, document.Duplicate([1]));
        document.Remove([0, 3, 9]);
        document.Commit();
        Assert.Equal("2 2 0", Order(document));

        document.Undo();
        document.Undo();
        Assert.Equal("2 3 0 1", Order(document));
        document.Redo();
        Assert.Equal("3 2 1 0", Order(document));
    }

    [Fact]
    public void WhatIsSaidOfAFrame_GoesWithIt_AndIsWhatTheGameReads()
    {
        var document = New();
        document.Insert(0, [0, 1, 2]);
        document.Change([1], f => f with { Seconds = 0.25f, Event = "hit", Value = "2", Pivot = new Vector2(0.5f, 0f) });
        document.Change([2], f => f with { Event = "step" });
        (document.Mode, document.FrameRate, document.Pivot) = (AnimationMode.PingPong, 12f, new Vector2(0.5f, 0.25f));
        document.Move([1], 0);
        document.Save();
        Assert.False(document.IsDirty);

        var clip = SpriteAnimationClip.Parse(File.ReadAllText(_file), "walk");
        Assert.Equal((0.25f, new AnimationEvent("hit", "2"), (0.5f, 0f)), (clip.DurationOf(0), clip.Events[0], clip.PivotOf(0)!.Value));
        Assert.Equal((true, true, 12f, new AnimationEvent("step"), (0.5f, 0.25f)), (clip.Loop, clip.PingPong, clip.FrameRate, clip.Events[2], clip.PivotOf(1)!.Value));
        var again = new SpriteAnimationDocument(_file);
        Assert.Equal(document.Frames, again.Frames);
        Assert.False(again.IsDirty);

        var row = SpriteAnimationClip.Parse(again.Like([4, 5]), "row");
        Assert.Equal((2, 12f, true, 0), (row.Frames.Count, row.FrameRate, row.PingPong, row.Events.Count));
    }

    [Fact]
    public void AnOldFile_StaysAsItIs_WithWhatTheEditorDoesNotKnow()
    {
        File.WriteAllText(_file, $$"""{ "schemaVersion": 1, "texture": "asset:{{Sheet}}", "frameWidth": 16, "frameHeight": 8, "columns": 4, "frames": [0, 1, 1], "events": { "1": "step" }, "mine": 7 }""");
        var document = new SpriteAnimationDocument(_file);
        Assert.False(document.IsDirty);
        Assert.Equal((AnimationMode.Loop, 10f, "step"), (document.Mode, document.FrameRate, document.Frames[1].Event));
        document.Remove([0]);
        document.Save();
        var saved = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(_file));
        Assert.Equal((7, "step", null), ((int)saved["mine"]!, (string?)saved["events"]!["0"], saved["durations"]));
    }

    [Fact]
    public void RowsOfASheet_AreItsMovements_WithoutTheEmptyCells()
    {
        var image = new Image(9, 6, new byte[9 * 6 * 4]); // cells of 2 x 2 with a gap of one: 3 x 2
        void Dot(int x, int y) => image.Pixels[(((y * 9) + x) * 4) + 3] = 255;
        Dot(0, 0);
        Dot(4, 1);
        Dot(2, 3); // in the gap: no cell has it
        Dot(6, 4);
        var grid = new SheetGrid(Sheet, 2, 2, 1, 0, 1).Fitted(9);
        Assert.Equal((3, 2), (grid.Columns, grid.RowsIn(6)));
        Assert.Equal([(0, "0 1"), (1, "5")], grid.Rows(image).Select(r => (r.Row, string.Join(' ', r.Cells))));
    }
}
