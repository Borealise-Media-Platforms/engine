// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>LINQ and tuples run host code for the guest: that work has budgets as well.</summary>
public sealed class QueryTests
{
    [Theory]
    [InlineData("return Enumerable.Range(0, int.MaxValue).Count();", "instructions")]
    [InlineData("return Enumerable.Repeat(1, int.MaxValue).Where(n => n > 1).Count();", "instructions")]
    [InlineData("return Enumerable.Range(0, 1000).SelectMany(a => Enumerable.Range(0, 1000).SelectMany(b => Enumerable.Range(0, 1000))).Sum();", "instructions")]
    [InlineData("IEnumerable<int> all = new[] { 1 }; for (int i = 0; i < 20000; i++) all = all.Append(i); return all.Count();", "nested deeper")]
    [InlineData("return Down(100000).Count();", "nested deeper")]
    [InlineData("IEnumerable<int> all = new[] { 1 }; for (int i = 0; i < 20000; i++) { var before = all; all = all.OrderBy(n => n); } return all.First();", "nested deeper")]
    [InlineData("return $\"{1:D999999999}\".Length;", "Format specifier")]
    [InlineData("return string.Format(\"{0,999999999}\", 1).Length;", "string longer")]
    public void AnEndlessOrBottomlessQuery_Stops(string body, string because)
    {
        var module = Guest.Load($$"""
            using System; using System.Collections.Generic; using System.Linq;
            public static class Program
            {
                static IEnumerable<int> Down(int n) => n == 0 ? new[] { 1 } : new[] { 1 }.SelectMany(_ => Down(n - 1));
                public static int Run() { try { {{body}} } finally { } }
            }
            """);

        var stopped = Assert.Throws<CilRuntimeException>(() => Guest.Interpret(module, typeof(int)));

        Assert.Contains(because, stopped.Message, StringComparison.Ordinal);
        Assert.Throws<CilRuntimeException>(() => Guest.Interpret(module, typeof(int))); // the module goes on
    }

    [Fact]
    public void AQueryKeptInAField_RunsInALaterCall()
    {
        var module = Guest.Load("""
            using System.Collections.Generic; using System.Linq;
            public static class Program
            {
                static IEnumerator<int> walk = Enumerable.Range(1, 5).Where(n => n % 2 == 1).Select(n => n * 10).GetEnumerator();
                public static int Run() => walk.MoveNext() ? walk.Current : -1;
            }
            """);

        Assert.Equal([10, 30, 50, -1, -1], Enumerable.Range(0, 5).Select(_ => Guest.Interpret(module, typeof(int))));
    }

    [Fact]
    public void AStructCannotHoldItself_ThroughATuple()
    {
        // The compiler refuses the source, so the check is on what the loader makes of a tuple of the guest's own struct.
        var module = Guest.Load("public struct A { public int X; } public struct B { public (A First, A Second) Both; } public static class Program { public static int Run() { var b = new B(); b.Both.Second.X = 4; return b.Both.First.X + b.Both.Second.X; } }");

        Assert.Equal(4, Guest.Interpret(module, typeof(int)));
    }

    [Fact]
    public void AModule_CountsWhatItsCallsCost()
    {
        var module = Guest.Load("using System.Linq; public static class Program { public static int Run() => Enumerable.Range(0, 1000).Count(n => n > 5); }");
        var loaded = module.Instructions;

        Guest.Interpret(module, typeof(int));
        var once = module.Instructions - loaded;
        Guest.Interpret(module, typeof(int));

        Assert.InRange(once, 4000, 20000);
        Assert.InRange(module.Instructions - loaded, 2 * once - 100, 2 * once); // the first run also makes the delegate
    }
}
