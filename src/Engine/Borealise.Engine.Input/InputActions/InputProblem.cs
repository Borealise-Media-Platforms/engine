// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.InputActions;

/// <summary>A processor or setting that could not be used. <paramref name="Critical"/>: a required source failed.</summary>
public sealed record InputProblem(string Source, string Message, bool Critical = false);
