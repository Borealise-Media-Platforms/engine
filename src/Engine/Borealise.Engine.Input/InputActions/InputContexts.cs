// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.InputActions;

/// <summary>The active <see cref="InputContext"/>s, highest priority first (equal priorities: the newest first).</summary>
public sealed class InputContexts
{
    private readonly List<InputContext> _active = [];

    public IReadOnlyList<InputContext> Active => _active;

    /// <summary>Raised when a context starts or ends (diagnostics, focus).</summary>
    public event Action? Changed;

    /// <summary>Activates a context; activating it again changes nothing.</summary>
    public void Push(InputContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_active.Contains(context))
        {
            return;
        }

        var at = _active.FindIndex(c => c.Priority <= context.Priority);
        _active.Insert(at < 0 ? _active.Count : at, context);
        Changed?.Invoke();
    }

    public void Remove(InputContext context)
    {
        if (_active.Remove(context))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Whether the action gets through (see <see cref="InputContext"/> for the rule).</summary>
    public bool Allows(string action)
    {
        foreach (var context in _active)
        {
            if (context.Decides(action) is { } decided)
            {
                return decided;
            }
        }

        return true;
    }
}
