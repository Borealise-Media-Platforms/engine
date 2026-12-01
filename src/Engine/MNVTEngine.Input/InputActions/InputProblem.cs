// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

namespace MNVTEngine.InputActions;

/// <summary>A processor or setting that could not be used. <paramref name="Critical"/>: a required source failed.</summary>
public sealed record InputProblem(string Source, string Message, bool Critical = false);
