// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace AOT;

/// <summary>
/// Unity's marker for native callbacks, which the Discord bindings put on theirs. .NET needs none: this stands in so the
/// generated code compiles unchanged.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class MonoPInvokeCallbackAttribute(Type type) : Attribute
{
    public Type Type { get; } = type;
}
