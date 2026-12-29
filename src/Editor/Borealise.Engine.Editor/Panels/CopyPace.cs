// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Panels;

/// <summary>When a rendered picture is copied off the GPU for the shell: after it changed, and not more often than <paramref name="atMost"/>.</summary>
internal sealed class CopyPace(TimeSpan atMost)
{
    private DateTime _last;
    private bool _wanted = true;

    /// <summary>The next frame is wanted, without a wait.</summary>
    public void Soon() => (_last, _wanted) = (DateTime.MinValue, true);

    /// <summary>Tells of a drawn frame; a change is not forgotten while it waits.</summary>
    public void Note(bool changed) => _wanted |= changed;

    /// <summary>Whether to copy now; it counts as done then.</summary>
    public bool Take(DateTime now)
    {
        if (!_wanted || now - _last < atMost)
        {
            return false;
        }

        (_last, _wanted) = (now, false);
        return true;
    }
}
