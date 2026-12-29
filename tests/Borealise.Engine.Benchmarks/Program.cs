// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using System.Globalization;
using Borealise.Engine.Benchmarks;
using Borealise.Engine.Core.Diagnostics;

// Borealise.Engine.Benchmarks [name...]: one line a scene, then how much longer the frames of a scene twice as large take.
// Machines differ in speed, so compare the bytes and the last number; the times are only written down.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var chosen = Scenes.All.Where(s => args.Length == 0 || args.Any(a => s.Name.StartsWith(a, StringComparison.OrdinalIgnoreCase))).ToList();
if (chosen.Count == 0)
{
    Console.Error.WriteLine($"No such scene. There are: {string.Join(", ", Scenes.All.Select(s => s.Name))}");
    return 1;
}

Console.WriteLine($"{"scene",-16}{"size",7}{"avg ms",10}{"95% ms",10}{"max ms",10}{"B/frame",12}{"GC",5}{"x2 size",9}");
foreach (var scene in chosen)
{
    _ = Run(scene, Math.Max(1, scene.Size / 10), 0.3); // the compiler's work is not the scene's
    var one = Run(scene, scene.Size, 3);
    var two = Run(scene, scene.Size * 2, 3);
    Console.WriteLine($"{scene.Name,-16}{scene.Size,7}{one.Stats.MeanMs,10:0.000}{one.Stats.P95Ms,10:0.000}{one.Stats.MaxMs,10:0.000}{one.Bytes,12:N0}{one.Collections,5}{two.Stats.MeanMs / one.Stats.MeanMs,8:0.0}x");
}

return 0;

static (FrameTimeStats Stats, long Bytes, int Collections) Run(BenchmarkScene scene, int size, double seconds)
{
    using var run = scene.Build(size);
    for (var i = 0; i < run.WarmUp; i++)
    {
        run.Prepare();
        run.Frame();
    }

    GC.Collect();
    GC.WaitForPendingFinalizers();
    var (times, bytes, frames, collections) = (new FrameTimeRecorder(), 0L, 0, 0);
    for (var clock = Stopwatch.StartNew(); frames < 3 || (clock.Elapsed.TotalSeconds < seconds && frames < 600); frames++)
    {
        run.Prepare();
        var (allocated, collected, began) = (GC.GetAllocatedBytesForCurrentThread(), GC.CollectionCount(0), Stopwatch.GetTimestamp());
        run.Frame();
        times.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
        bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
        collections += GC.CollectionCount(0) - collected;
    }

    return (times.Take()!, bytes / frames, collections);
}
