// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.UI;

/// <summary>Where a <see cref="UIScreen"/> is in its life: created, initialized, shown, hidden (kept to show again), disposed.</summary>
public enum UIScreenState
{
    Created,
    Ready,
    Active,
    Inactive,
    Disposed,
}
