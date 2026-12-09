// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.InputActions;

/// <summary>
/// Marks an <see cref="InputProcessor"/> for discovery (<see cref="InputProcessorRegistry"/>): a new input source is a
/// new class with this attribute, nothing else to edit. Ids are unique; a higher <see cref="Priority"/> wins ties when
/// two sources were used in the same frame.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class InputProcessorAttribute(string id) : Attribute
{
    public string Id { get; } = id;

    public int Priority { get; init; }
}
