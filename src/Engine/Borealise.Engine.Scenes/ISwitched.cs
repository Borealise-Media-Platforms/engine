// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine;

/// <summary>Something a trigger turns on and off: a door opens, a UI screen shows. Implement it on a component of your own for a lamp or a trap.</summary>
public interface ISwitched
{
    void Switch(bool isOn);
}

/// <summary>A component with values that have names of their own instead of a property each: an inventory's items. A UI layout can show them.</summary>
public interface IGivesValues
{
    object? Give(string name);
}
