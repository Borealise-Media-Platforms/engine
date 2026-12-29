// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Structure;

namespace Borealise.Engine.Editor.Tests;

public sealed class StructureTests
{
    [Fact]
    public void LockingAnObjectMakesItAndItsChildrenUnpickable_AndLocksAndPinsRoundTrip()
    {
        var scene = new Scene();
        var parent = scene.CreateGameObject("Parent");
        var child = scene.CreateGameObject("Child", parent.Transform);
        var visibility = new SceneVisibility();

        visibility.ToggleLock(parent);
        visibility.TogglePin(child);
        Assert.Equal((false, false), (visibility.IsPickable(parent), visibility.IsPickable(child)));
        Assert.True(visibility.IsVisible(child)); // locked, not hidden: still drawn
        Assert.Equal((true, false), (visibility.IsLockedSelf(parent), visibility.IsLockedSelf(child)));

        var restored = new SceneVisibility();
        Assert.True(restored.Load(visibility.ToJson()));
        Assert.Equal((false, true), (restored.IsPickable(child), restored.IsPinned(child)));
        restored.ToggleLock(parent);
        Assert.True(restored.IsPickable(child));
    }

    [Fact]
    public void AnObjectCannotBeDraggedUnderItselfOrItsChildren()
    {
        var scene = new Scene();
        var parent = scene.CreateGameObject("Parent");
        var child = scene.CreateGameObject("Child", parent.Transform);
        var other = scene.CreateGameObject("Other");

        Assert.False(TreeOrder.CanMove([parent], parent, TreePlace.Inside));
        Assert.False(TreeOrder.CanMove([parent], child, TreePlace.Inside));
        Assert.False(TreeOrder.Move([child], parent, TreePlace.Inside)); // already there: nothing to undo
        Assert.False(TreeOrder.Move([other], null, TreePlace.After));
        Assert.True(TreeOrder.CanMove([child], null, TreePlace.After));
        Assert.True(TreeOrder.CanMove([parent], other, TreePlace.Inside));
    }

    [Fact]
    public void OldVisibilityFilesWithoutLocksStillLoad()
    {
        var scene = new Scene();
        var hidden = scene.CreateGameObject("Hidden");
        var visibility = new SceneVisibility();

        Assert.True(visibility.Load($$"""{ "hidden": ["{{hidden.Id}}"] }"""));
        Assert.Equal((true, false), (visibility.IsHiddenSelf(hidden), visibility.IsLockedSelf(hidden)));
    }

    [Fact]
    public void ASearchKeepsTheMatchesAndTheParentsThatLeadToThem()
    {
        var scene = new Scene();
        var room = scene.CreateGameObject("Room");
        var lamp = scene.CreateGameObject("Desk Lamp", room.Transform);
        var chair = scene.CreateGameObject("Chair", room.Transform);
        var outside = scene.CreateGameObject("Garden");

        var kept = StructureSnapshot.Matching(scene, "lamp");

        Assert.Equal(new HashSet<GameObject> { room, lamp }, kept);
        Assert.DoesNotContain(chair, kept);
        Assert.DoesNotContain(outside, kept);
    }

    [Fact]
    public void TheSnapshotChangesWithWhatTheTreeShows()
    {
        var scene = new Scene();
        var box = scene.CreateGameObject("Box");
        var visibility = new SceneVisibility();
        var open = new HashSet<Guid>();
        var before = StructureSnapshot.Of(scene, visibility, null, open, "");

        Assert.Equal(before, StructureSnapshot.Of(scene, visibility, null, open, ""));
        box.Name = "Crate";
        var renamed = StructureSnapshot.Of(scene, visibility, null, open, "");
        Assert.NotEqual(before, renamed);
        visibility.ToggleLock(box);
        Assert.NotEqual(renamed, StructureSnapshot.Of(scene, visibility, null, open, ""));
        Assert.NotEqual(renamed, StructureSnapshot.Of(scene, new SceneVisibility(), box.Id, open, ""));
    }
}
