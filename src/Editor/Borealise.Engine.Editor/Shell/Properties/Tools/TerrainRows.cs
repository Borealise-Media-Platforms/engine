// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// What the terrain tool's panels share: rows that follow their values on <see cref="Refresh"/>, and edits recorded in
/// the world's history. A row's edit applies at once and is recorded once it settles (<see cref="Later"/>), so dragging
/// a label does not save the world on every step, as the ImGui fields committed on release.
/// </summary>
internal sealed class TerrainRows
{
    private readonly EditorApp _editor;
    private readonly List<Action> _refreshes = [];
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string? _pending;

    public TerrainRows(EditorApp editor)
    {
        _editor = editor;
        _settle.Tick += (_, _) => Flush();
    }

    public TerrainEditor Editor => _editor.ShellContext.TerrainEditor;

    public void Clear()
    {
        Flush();
        _refreshes.Clear();
    }

    public void Refresh()
    {
        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    /// <summary>Shows an edit now (the world remeshes what changed) without recording it.</summary>
    public void Changed()
    {
        Editor.Project?.World.FlushDirty();
        Editor.Target?.MarkChanged();
    }

    /// <summary>Records an edit now.</summary>
    public void Commit(string label)
    {
        Flush();
        Editor.Commit(label);
    }

    /// <summary>Shows an edit now and records it once edits stop for a moment.</summary>
    public void Later(string label)
    {
        Changed();
        if (_pending is not null && _pending != label)
        {
            Flush();
        }

        _pending = label;
        _settle.Stop();
        _settle.Start();
    }

    public PropertyRow Add(PropertyRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _refreshes.Add(row.Refresh);
        row.Refresh();
        return row;
    }

    public PropertyRow Number(string label, Func<double> get, Action<double> set, string commit, double step = 0.05, bool integer = false) =>
        Add(PropertyEditors.Number(label, get, v =>
        {
            set(v);
            Later(commit);
        }, step, integer));

    /// <summary>A brush setting: not part of the world, so not recorded.</summary>
    public PropertyRow Setting(string label, Func<double> get, Action<double> set, double min, double max, double step = 0.05) =>
        Add(PropertyEditors.Number(label, get, v => set(Math.Clamp(v, min, max)), step));

    public PropertyRow Switch(string label, Func<bool> get, Action<bool> set, string commit) =>
        Add(PropertyEditors.Switch(label, get, v =>
        {
            set(v);
            Commit(commit);
        }));

    /// <summary>A texture reference (stored as <c>asset:</c> text): picked from the project's textures.</summary>
    public PropertyRow Texture(string label, Func<string> get, Action<string> set, string commit)
    {
        var assets = _editor.ShellContext.Session.Assets;
        return Add(PropertyEditors.Pick(
            label,
            () => [.. assets.Assets.Where(a => a.Type == AssetTypes.Texture).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)new AssetRef(a.Guid).ToString()))],
            () => get() is var current && AssetRef.TryParse(current, out var reference) && assets.Get(reference.Guid) is { } record ? record.Name : current.Length > 0 ? current : "None",
            value =>
            {
                set((string)value!);
                Commit(commit);
            }));
    }

    public static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 4, 2) };
        button.Click += (_, _) => click();
        return button;
    }

    private void Flush()
    {
        _settle.Stop();
        if (_pending is { } label)
        {
            _pending = null;
            Editor.Commit(label);
        }
    }
}
