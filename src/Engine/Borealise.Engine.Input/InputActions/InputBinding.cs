// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.InputActions;

/// <summary>
/// One control of one source driving an action: <c>new("move", "keyboard", "W", Component: 1)</c>. <paramref name="Scale"/>
/// turns a key into a direction (-1 for S) or sets a sensitivity; <paramref name="Component"/> is 0 (x) or 1 (y) of a
/// two-dimensional action.
/// </summary>
public sealed record InputBinding(string Action, string Processor, string Control, float Scale = 1f, int Component = 0);
