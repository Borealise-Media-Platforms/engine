// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Borealise.Engine.Editor.Shell;

/// <summary>Makes one step to undo of what is changed while a mouse button is held: a number dragged by its name, a corner pulled.</summary>
internal sealed class EditSteps
{
    private readonly Action _commit;
    private bool _held;
    private bool _waiting;

    public EditSteps(Control view, Action commit)
    {
        _commit = commit;
        view.AddHandler(InputElement.PointerPressedEvent, (_, _) => _held = true, RoutingStrategies.Tunnel, handledEventsToo: true);
        view.AddHandler(InputElement.PointerReleasedEvent, (_, _) =>
        {
            _held = false;
            if (_waiting)
            {
                Edited();
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>Something was changed: a step now, or when the button is let go.</summary>
    public void Edited()
    {
        _waiting = _held;
        if (!_held)
        {
            _commit();
        }
    }
}
