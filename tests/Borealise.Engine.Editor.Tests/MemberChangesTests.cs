// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Tests;

public sealed class Jumper : Component
{
    [Header("Jumping"), Space(4), Tooltip("How high it goes."), Range(10, 0)]
    public float Height = 3f;

    [Multiline(5)]
    public string Story = "";

    [Range(0, 1)]
    public List<float> Chances = [];

    public Vector2 Push;
    public Wave Wave = new();
    public List<Wave> Waves = [];
}

public sealed class MemberChangesTests
{
    private static readonly IReadOnlyList<InspectableMember> Members = MemberInspector.GetMembers(typeof(Jumper));

    private static InspectableMember Member(string name) => Members.Single(m => m.Name == name);

    [Fact]
    public void AttributesReachTheEditor()
    {
        var height = Member("Height");
        Assert.Equal(("Jumping", 4f, "How high it goes.", (0d, 10d)), (height.Header, height.Space, height.Tooltip, height.Range!.Value));
        Assert.Equal((5, 1, null), (Member("Story").Lines, height.Lines, Member("Story").Range));
        Assert.Equal((0d, 1d), Member("Chances").Element!.Range);
    }

    /// <summary>They are only for the editor: what a scene stores, and so a game, is the same with and without them.</summary>
    [Fact]
    public void AttributesDoNotChangeWhatIsSaved()
    {
        var jumper = new Scene("S").CreateGameObject("A").AddComponent<Jumper>();
        (jumper.Height, jumper.Story) = (50f, "One\nTwo"); // the game may leave the range
        var values = SceneSerializer.SerializeComponent(jumper);
        var other = new Scene("S").CreateGameObject("B").AddComponent<Jumper>();
        Assert.Empty(SceneSerializer.PopulateComponent(other, values));
        Assert.Equal((50f, "One\nTwo"), (other.Height, other.Story));
    }

    [Fact]
    public void OnlyWhatChanged_GoesToTheOthers()
    {
        Assert.True(MemberChanges.For(Member("Push"), new Vector2(1, 2), new Vector2(9, 2), new Vector2(5, 6), out var push));
        Assert.Equal(new Vector2(9, 6), push);

        var (before, own) = (new Wave { Enemy = "slime", Count = 1 }, new Wave { Enemy = "bat", Count = 7, Timing = new WaveTiming { Delay = 1f, Seed = 5 } });
        var after = new Wave { Enemy = "slime", Count = 2, Timing = new WaveTiming { Delay = 3f } };
        Assert.True(MemberChanges.For(Member("Wave"), before, after, own, out var made));
        var wave = (Wave)made!;
        Assert.Equal(("bat", 2, 3f, 5L), (wave.Enemy, wave.Count, wave.Timing.Delay, wave.Timing.Seed));
        Assert.Equal(7, own.Count); // it was not changed in place
    }

    /// <summary>Typing over the dash what the shown object has already still lines the others up.</summary>
    [Fact]
    public void WhatWasTyped_GoesToTheOthers_AlsoWhenTheShownOneHadIt()
    {
        var same = new Vector2(1, 2);
        Assert.True(MemberChanges.For(Member("Push"), same, same, new Vector2(5, 6), "0", out var push));
        Assert.Equal(new Vector2(1, 6), push);

        var (shown, own) = (new Wave { Count = 1, Timing = new WaveTiming { Delay = 1f } }, new Wave { Enemy = "bat", Count = 7, Timing = new WaveTiming { Delay = 9f, Seed = 5 } });
        Assert.True(MemberChanges.For(Member("Wave"), shown, shown, own, "Timing.Delay", out var made));
        var wave = (Wave)made!;
        Assert.Equal(("bat", 7, 1f, 5L), (wave.Enemy, wave.Count, wave.Timing.Delay, wave.Timing.Seed));
        Assert.Equal(9f, own.Timing.Delay);
    }

    [Fact]
    public void AList_GoesOnlyToThoseThatHadTheSame()
    {
        var waves = Member("Waves");
        List<Wave> before = [new Wave { Count = 1 }], after = [new Wave { Count = 1 }, new Wave { Count = 2 }], same = [new Wave { Count = 1 }], other = [new Wave { Count = 4 }];
        Assert.False(MemberChanges.For(waves, before, after, other, out _));
        Assert.True(MemberChanges.For(waves, before, after, same, out var made));
        var list = (List<Wave>)made!;
        Assert.Equal([1, 2], list.Select(w => w.Count));
        Assert.NotSame(after[1], list[1]);
        Assert.True(MemberChanges.Same(waves, after, list));
        Assert.False(MemberChanges.Same(waves, after, before));
        Assert.True(MemberChanges.Same(Member("Story"), null, ""));
    }

    [Fact]
    public void Entries_AreMovedByWhereTheyAreDropped()
    {
        List<int> list = [0, 1, 2, 3];
        Assert.True(ListEdits.Move(list, 0, 3));
        Assert.Equal([1, 2, 0, 3], list);
        Assert.True(ListEdits.Move(list, 3, 0));
        Assert.Equal([3, 1, 2, 0], list);
        Assert.True(ListEdits.Move(list, 0, 4));
        Assert.Equal([1, 2, 0, 3], list);
        Assert.False(ListEdits.Move(list, 1, 1) || ListEdits.Move(list, 1, 2) || ListEdits.Move(list, 4, 0) || ListEdits.Move(list, 0, 5));
    }
}
