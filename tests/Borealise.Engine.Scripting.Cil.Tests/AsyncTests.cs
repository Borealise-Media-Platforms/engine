// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>Awaits that wait: the host's ticks resume them, in order, under budgets and the pending limit.</summary>
public sealed class AsyncTests
{
    private const string Source = """
        using System;
        using System.Threading.Tasks;
        public static class Program
        {
            public static string Log = "";
            static async Task<int> Later(int ms, int value) { await Task.Delay(ms); Log += "d" + ms + ";"; return value; }
            public static async void Run()
            {
                Log += "start;";
                await Task.Yield();
                Log += "yielded;";
                var slow = Later(500, 2);
                var fast = Later(100, 1);
                var sum = await slow + await fast;
                Log += "sum " + sum + ";";
                try { await Task.Delay(50); throw new InvalidOperationException("late"); }
                catch (InvalidOperationException e) { Log += e.Message + ";"; }
            }
            public static async void Spin() { while (true) { Log += "."; await Task.Yield(); } }
            public static async void Crash() { await Task.Yield(); throw new InvalidOperationException("boom"); }
            public static void Many() { for (int i = 0; i < 20000; i++) Task.Delay(1000); }
            public static string Early() { try { return "" + Later(10, 1).Result; } catch (InvalidOperationException e) { return e.Message; } }
            public static string Read() => Log;
        }
        """;

    private static CilModule Load() => Guest.Load(Source);

    private static string Read(CilModule module) => (string)module.Invoke(module.FindType("Program")!.FindMethod("Read")!).Reference!;

    private static void Call(CilModule module, string name) => module.Invoke(module.FindType("Program")!.FindMethod(name)!);

    [Fact]
    public void Awaits_ResumeOnTheTicks_ThatFinishThem()
    {
        var module = Load();

        Call(module, "Run");
        Assert.Equal("start;", Read(module));
        module.Tick(TimeSpan.Zero);
        Assert.Equal("start;yielded;", Read(module));
        module.Tick(TimeSpan.FromMilliseconds(200));
        Assert.Equal("start;yielded;d100;", Read(module));
        module.Tick(TimeSpan.FromMilliseconds(300));
        Assert.Equal("start;yielded;d100;d500;sum 3;", Read(module));
        module.Tick(TimeSpan.FromMilliseconds(50));
        Assert.Equal("start;yielded;d100;d500;sum 3;late;", Read(module));
    }

    [Fact]
    public void AnEndlessLoopOfYields_RunsOnceATick()
    {
        var module = Load();

        Call(module, "Spin");
        module.Tick(TimeSpan.Zero);
        module.Tick(TimeSpan.Zero);

        Assert.Equal("...", Read(module));
    }

    [Fact]
    public void AnAsyncVoidException_FaultsTheTick_ThatResumesIt()
    {
        var module = Load();
        Call(module, "Crash");

        var fault = Assert.Throws<CilRuntimeException>(() => module.Tick(TimeSpan.Zero));

        Assert.Equal(CilFaultKind.Unhandled, fault.Kind);
        Assert.Contains("boom", fault.Message, StringComparison.Ordinal);
        module.Tick(TimeSpan.Zero);
    }

    [Fact]
    public void TooManyTimers_RunOutOfBudget()
    {
        var module = Load();

        var fault = Assert.Throws<CilRuntimeException>(() => Call(module, "Many"));

        Assert.Equal(CilFaultKind.Budget, fault.Kind);
    }

    [Fact]
    public void TheResultOfAnUnfinishedTask_IsAnException_NotAWait()
    {
        var module = Load();

        var message = (string)module.Invoke(module.FindType("Program")!.FindMethod("Early")!).Reference!;

        Assert.Contains("await it", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Task.Delay(10).Wait();")]
    [InlineData("var n = Task.Delay(10).ContinueWith(t => 1).Result;")]
    public void BlockingOnATask_IsRefused(string body) =>
        Assert.Throws<CilVerificationException>(() => Guest.Load($"public static class Program {{ public static void Run() {{ {body} }} }}".Replace("Task.", "System.Threading.Tasks.Task.", StringComparison.Ordinal)));
}
