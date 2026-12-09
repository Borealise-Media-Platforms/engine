// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Diagnostics;

/// <summary>A titled list in the Script Debugger; <see cref="Key"/> keeps its open state while the title changes.</summary>
internal sealed record DebuggerSection(string Key, string Title, IReadOnlyList<string> Lines);

/// <summary>
/// What the Script Debugger shows, as the ImGui one had it: the status line, the stop's call stack and locals, and for
/// each mission runner its globals, missions with their objectives, and coroutines. Asset ids are shown as paths.
/// </summary>
internal static class DebuggerReport
{
    public static string Status(ScriptBreak? stop, bool playing, Func<string, string> pathOf)
    {
        ArgumentNullException.ThrowIfNull(pathOf);
        return stop is not null ? $"Stopped at {pathOf(stop.Runner.Script.ToString())}:{stop.Line} in '{stop.Fiber.Name}'"
            : playing ? "Running. Click a line number in a script's inspector to set a breakpoint."
            : "Enter Play Mode to debug scripts.";
    }

    public static List<DebuggerSection> Sections(ScriptBreak? stop, bool playing, IEnumerable<string> breakpoints, IEnumerable<MissionRunner> runners, Func<string, string> pathOf)
    {
        ArgumentNullException.ThrowIfNull(pathOf);
        var sections = new List<DebuggerSection>();
        if (stop is not null)
        {
            sections.Add(new("stack", "Call stack", [.. stop.Fiber.GetStackTrace().Select(f => $"at {f.Function} ({pathOf(f.Source)}:{f.Line})")]));
            sections.Add(new("locals", "Locals", [.. stop.Fiber.GetLocals().Select(l => $"{l.Name} = {l.Value}")]));
        }
        else if (!playing)
        {
            sections.Add(new("breakpoints", "Breakpoints", [.. breakpoints]));
        }

        foreach (var runner in runners)
        {
            if (runner.Vm is not { } vm)
            {
                continue;
            }

            var name = $"{runner.GameObject.Name}: {pathOf(runner.Script.ToString())}";
            var key = runner.Id.ToString();
            sections.Add(new(key + "/globals", name + " - Globals", [.. vm.Script.Globals.Select(g => $"{g.Name} = {vm.GetGlobal(g.Name)}")]));
            if (runner.Missions is { } missions)
            {
                sections.Add(new(key + "/missions", name + " - Missions", [.. missions.Missions.SelectMany(m => (string[])[$"{m.Key}: {m.Value.State}", .. m.Value.Objectives.Select(o => $"    {o.Key}: {o.Value.State}")])]));
            }

            sections.Add(new(key + "/coroutines", $"{name} - Coroutines ({vm.Fibers.Count})", [.. vm.Fibers.Select(Coroutine)]));
        }

        return sections;
    }

    private static string Coroutine(Borealise.Engine.Scripting.VM.ScriptFiber fiber)
    {
        var stack = fiber.GetStackTrace();
        return $"{fiber.Name}: {fiber.State}{(stack.Count > 0 ? $" at line {stack[0].Line}" : "")}";
    }
}
