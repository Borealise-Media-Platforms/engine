// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Newtonsoft.Json;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Unity's scene visibility: GameObjects hidden in the Scene view only (the Hierarchy's eye). A hidden object hides its
/// children too; nothing changes in the scene file or the game. <see cref="ShowHidden"/> (the Scene toolbar's toggle)
/// draws them anyway. Locked objects (and their children) cannot be picked in the Scene view; pinned ones head the
/// shell's Structure tree. Kept per user in the project's <c>Library/Editor</c> folder.
/// </summary>
public sealed class SceneVisibility
{
    private readonly HashSet<Guid> _hidden = [];
    private readonly HashSet<Guid> _locked = [];
    private readonly HashSet<Guid> _pinned = [];

    /// <summary>Raised after every change; save <see cref="ToJson"/> here.</summary>
    public event Action? Changed;

    /// <summary>Draw hidden objects anyway.</summary>
    public bool ShowHidden { get; set; }

    public int HiddenCount => _hidden.Count;

    /// <summary>Hidden itself (not through a parent): the Hierarchy shows its crossed-out eye.</summary>
    public bool IsHiddenSelf(GameObject gameObject) => gameObject is not null && _hidden.Contains(gameObject.Id);

    /// <summary>Drawn and pickable in the Scene view: neither it nor a parent is hidden (or hidden objects are shown).</summary>
    public bool IsVisible(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        if (ShowHidden || _hidden.Count == 0)
        {
            return true;
        }

        for (var transform = gameObject.Transform; transform is not null; transform = transform.Parent)
        {
            if (_hidden.Contains(transform.GameObject.Id))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Locked itself (not through a parent).</summary>
    public bool IsLockedSelf(GameObject gameObject) => gameObject is not null && _locked.Contains(gameObject.Id);

    public bool IsPinned(GameObject gameObject) => gameObject is not null && _pinned.Contains(gameObject.Id);

    /// <summary>Can be clicked in the Scene view: visible, and neither it nor a parent is locked.</summary>
    public bool IsPickable(GameObject gameObject)
    {
        if (!IsVisible(gameObject))
        {
            return false;
        }

        for (var transform = gameObject.Transform; transform is not null && _locked.Count > 0; transform = transform.Parent)
        {
            if (_locked.Contains(transform.GameObject.Id))
            {
                return false;
            }
        }

        return true;
    }

    public void Toggle(GameObject gameObject) => Flip(_hidden, gameObject);

    public void ToggleLock(GameObject gameObject) => Flip(_locked, gameObject);

    public void TogglePin(GameObject gameObject) => Flip(_pinned, gameObject);

    public void ShowAll()
    {
        _hidden.Clear();
        Changed?.Invoke();
    }

    public string ToJson() => JsonConvert.SerializeObject(new { hidden = _hidden.Order(), locked = _locked.Order(), pinned = _pinned.Order() });

    /// <summary>Loads saved visibility; a file that is not valid leaves nothing hidden and returns false.</summary>
    public bool Load(string? json)
    {
        _hidden.Clear();
        _locked.Clear();
        _pinned.Clear();
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            var stored = JsonConvert.DeserializeAnonymousType(json, new { hidden = Array.Empty<Guid>(), locked = Array.Empty<Guid>(), pinned = Array.Empty<Guid>() });
            _hidden.UnionWith(stored?.hidden ?? []);
            _locked.UnionWith(stored?.locked ?? []);
            _pinned.UnionWith(stored?.pinned ?? []);
            return stored?.hidden is not null;
        }
        catch (JsonException)
        {
            // Corrupt editor preferences: start with everything visible; the caller reports the false result.
            return false;
        }
    }

    private void Flip(HashSet<Guid> set, GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        if (!set.Remove(gameObject.Id))
        {
            set.Add(gameObject.Id);
        }

        Changed?.Invoke();
    }
}
