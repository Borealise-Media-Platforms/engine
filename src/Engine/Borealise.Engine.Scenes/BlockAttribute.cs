// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine;

/// <summary>
/// Makes a public method of yours a block on the Blocks page: <c>[Block("open the door, speed %speed")] public void Open(float speed)</c>. A <c>%</c> and the
/// parameter's name is the place for it. Numbers (<c>float</c>, <c>int</c>), <c>string</c>, <c>bool</c> and <c>GameObject</c> go in and come out. A method
/// of a component gets a place for the object that has the component.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class BlockAttribute(string text) : Attribute
{
    public string Text { get; } = text;
}
