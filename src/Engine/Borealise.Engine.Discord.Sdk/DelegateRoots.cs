// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using System.Collections.Concurrent;

namespace Discord.Sdk;

/// <summary>
/// Keeps alive the delegates the Discord bindings hand to the native library. The generated code makes a new delegate
/// for its static callback on every call; Mono keeps such thunks, CoreCLR collects them once the call returns, and the
/// library calling one later fails the process ("callback on a garbage collected delegate"). One delegate per callback
/// method, held for the life of the process: a few dozen, the SDK's whole callback surface.
/// </summary>
internal static class DelegateRoots
{
    private static readonly ConcurrentDictionary<(Type, System.Reflection.MethodInfo), Delegate> Roots = new();

    public static T Keep<T>(T callback)
        where T : Delegate => (T)Roots.GetOrAdd((typeof(T), callback.Method), _ => callback);
}
