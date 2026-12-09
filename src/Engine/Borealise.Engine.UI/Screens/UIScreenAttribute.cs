// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.UI;

/// <summary>
/// Marks a <see cref="UIScreen"/> for discovery (<see cref="UIScreenRegistry{TScreen}"/>): a new screen is a new class with
/// this attribute, nothing else to edit. What a navigation shows of it (title, group, order, icon, key) lives here too,
/// so a menu builds itself from the registry.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class UIScreenAttribute(string id) : Attribute
{
    public string Id { get; } = id;

    public string? Title { get; init; }

    /// <summary>The navigation group it is listed under; groups follow the lowest <see cref="Order"/> in them.</summary>
    public string? Group { get; init; }

    /// <summary>Position in the navigation (and discovery order), lowest first.</summary>
    public int Order { get; init; }

    /// <summary>An icon-font glyph for the navigation.</summary>
    public string? Icon { get; init; }

    /// <summary>The key hint shown beside it ("F"); the game's input binds the key.</summary>
    public string? Key { get; init; }

    /// <summary>Not listed in the navigation (reached from another screen: a profile, a form).</summary>
    public bool Hidden { get; init; }
}
