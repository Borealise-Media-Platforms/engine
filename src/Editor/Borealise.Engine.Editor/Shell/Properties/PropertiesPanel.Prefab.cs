// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>What a prefab's copy has different: the lines at its fields, their menus and the list of all of it.</summary>
internal sealed partial class PropertiesPanel
{
    private readonly List<(PropertyRow Row, Component Component, string Member)> _members = [];
    private readonly Dictionary<Type, Dictionary<string, string>> _keys = []; // of the shown components, for one build of the rows: a reload brings other types
    private IReadOnlyList<PrefabChange> _changes = [];
    private (Guid Copy, string? Scene, string? Prefab) _changesOf;
    private Button? _changesButton;
    private PrefabChangesView? _changesView;

    private PropertyRow Of(Component component, string member, PropertyRow row)
    {
        _members.Add((row, component, component is Transform ? char.ToLowerInvariant(member[0]) + member[1..] : KeyOf(component.GetType(), member)));
        return row;
    }

    private string KeyOf(Type type, string member)
    {
        if (!_keys.TryGetValue(type, out var keys))
        {
            _keys[type] = keys = SceneSerializer.SerializedMembers(type).DistinctBy(m => m.MemberName).ToDictionary(m => m.MemberName, m => m.JsonKey);
        }

        return keys.GetValueOrDefault(member, member);
    }

    private void ForgetChanges()
    {
        _members.Clear();
        _keys.Clear();
        _changesButton = null;
        _changesOf = default;
        _changes = [];
    }

    private Button ChangesButton(GameObject copy)
    {
        var id = copy.Id;
        _changesView = new PrefabChangesView(change => Revert(id, change), change => Apply(id, change));
        _changesButton = new Button { FontSize = 12, Padding = new Thickness(8, 2), IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left, Flyout = new Flyout { Content = _changesView, Placement = PlacementMode.BottomEdgeAlignedRight } };
        ToolTip.SetTip(_changesButton, "What is different here than in the prefab, each to be reverted or applied by itself");
        return _changesButton;
    }

    private void Revert(Guid copy, PrefabChange change) => _editor.Shell(() => _editor.ShellContext.RevertPrefab([(copy, change)]));

    private void Apply(Guid copy, PrefabChange change) => _editor.Shell(() =>
    {
        if (_editor.ShellScene?.FindById(copy) is { } now)
        {
            _editor.ShellContext.ApplyPrefab(now, change);
        }
    });

    /// <summary>Looks again only when the scene has a new undo step or the prefab's file another content.</summary>
    private void RefreshChanges()
    {
        var (context, session) = (_editor.ShellContext, _editor.ShellContext.Session);
        var copy = context.PlayMode.IsPlaying ? null : PrefabLinks.RootOf(_shown);
        var of = copy is null ? default : (copy.Id, session.History.Snapshot, session.Assets.Get(copy.Prefab.Guid)?.SourceHash);
        if (of.Id == _changesOf.Copy && ReferenceEquals(of.Snapshot, _changesOf.Scene) && of.SourceHash == _changesOf.Prefab)
        {
            return;
        }

        _changesOf = of;
        _changes = copy is null || of.SourceHash is null ? [] : Different(copy);
        var shown = _shown!;
        foreach (var (row, component, member) in _members)
        {
            var change = _changes.FirstOrDefault(c => c.Kind == PrefabChangeKind.Value && c.Member == member && c.Object == shown.Id && c.Component == (component is Transform ? null : component.Id));
            row.ShowChanged(change is not null, change is null || copy is null ? null : anchor => ShellMenu.Open(anchor, Entries(copy.Id, change, component), _editor.Shell, atPointer: true));
        }

        if (_changesButton is { } button && copy is not null)
        {
            button.IsVisible = _changes.Count > 0;
            button.Content = Words.Count(_changes.Count, "change");
            _changesView?.Show(_changes, session, copy);
            if (_changes.Count == 0)
            {
                button.Flyout?.Hide();
            }
        }
    }

    private IReadOnlyList<PrefabChange> Different(GameObject copy)
    {
        try
        {
            return PrefabLinks.Changes(_editor.ShellContext.Session, copy);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SerializationException or Newtonsoft.Json.JsonException)
        {
            EditorLog.ActionFailed(_editor.ShellContext.Logger, ex, "Compare with the prefab");
            return [];
        }
    }

    private List<MenuEntry> Entries(Guid copy, PrefabChange change, Component component) =>
    [
        new("Revert to prefab", Action: () => _editor.ShellContext.RevertPrefab(OnAll(copy, change, component))),
        new(change.PointsOutside ? "Apply to prefab (it points outside the prefab)" : "Apply to prefab", Action: () => Apply(copy, change), Enabled: !change.PointsOutside && _count == 1),
    ];

    /// <summary>The same field on every selected object that has it different from its own prefab.</summary>
    private List<(Guid Copy, PrefabChange Change)> OnAll(Guid copy, PrefabChange change, Component component)
    {
        List<(Guid, PrefabChange)> all = [(copy, change)];
        foreach (var other in _editor.ShellSame(component).Where(c => c != component))
        {
            if (PrefabLinks.RootOf(other.GameObject) is { } root)
            {
                all.AddRange(Different(root).Where(c => c.Kind == change.Kind && c.Member == change.Member && c.Object == other.GameObject.Id && c.Component == (other is Transform ? null : other.Id)).Select(c => (root.Id, c)));
            }
        }

        return all;
    }
}
