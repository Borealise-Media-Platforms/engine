// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>What a guest may not use is refused before it runs, naming what it tried.</summary>
public sealed class SandboxTests
{
    [Theory]
    [InlineData("System.IO.File.ReadAllText(\"secrets.txt\");", "System.IO.File::ReadAllText(System.String)")]
    [InlineData("System.Console.WriteLine(\"hi\");", "System.Console::WriteLine(System.String)")]
    [InlineData("System.Environment.Exit(1);", "System.Environment::Exit(System.Int32)")]
    [InlineData("var t = new System.Threading.Thread(Run);", "System.Threading.ThreadStart")]
    [InlineData("var m = typeof(Program).GetMethods();", "reflection")]
    [InlineData("var w = new System.WeakReference<object>(null);", "System.WeakReference`1<System.Object>")]
        [InlineData("unsafe { int* p = stackalloc int[4]; p[0] = 1; }", "localloc")]
    [InlineData("var h = System.Runtime.InteropServices.Marshal.AllocHGlobal(10);", "System.Runtime.InteropServices.Marshal::AllocHGlobal(System.Int32)")]
    [InlineData("var x = GetTickCount();", "native code")]
    public void ForbiddenCode_IsRejected_NamingWhatItUses(string body, string named)
    {
        var source = $$"""
            public static class Program
            {
                [System.Runtime.InteropServices.DllImport("kernel32")] static extern int GetTickCount();
                public static void Run() { {{body}} }
            }
            """;
        if (!body.Contains("GetTickCount", StringComparison.Ordinal))
        {
            source = source.Replace("[System.Runtime.InteropServices.DllImport(\"kernel32\")] static extern int GetTickCount();", "", StringComparison.Ordinal);
        }

        var rejected = Assert.Throws<CilVerificationException>(() => Guest.Load(source));

        Assert.Contains(rejected.Problems, p => p.Contains(named, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("public class C<T> { public static void Grow() => C<C<T>>.Grow(); } public static class Program { public static void Run() => C<int>.Grow(); }")]
    [InlineData("public struct P<A, B> { } public static class G<T> { public static void Grow() => G<P<T, T>>.Grow(); } public static class Program { public static void Run() => G<int>.Grow(); }")]
    [InlineData("public static class G<T> { public static void Grow() => G<(T, T)>.Grow(); } public static class Program { public static void Run() => G<int>.Grow(); }")]
    [InlineData("public static class Program { static void Grow<T>() => Grow<T[]>(); public static void Run() => Grow<int>(); }")]
    public void GenericsThatInstantiateWithoutEnd_AreRejected(string source)
    {
        var rejected = Assert.Throws<CilVerificationException>(() => Guest.Load(source));

        Assert.Contains(rejected.Problems, p => p.Contains("instantiate without end", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("public class Stream : System.IO.MemoryStream { }", "System.IO.MemoryStream")]
    [InlineData("public class Field { public System.IO.FileInfo? File; }", "System.IO.FileInfo")]
    public void ForbiddenTypes_AreRejected(string source, string named)
    {
        var rejected = Assert.Throws<CilVerificationException>(() => Guest.Load(source));

        Assert.Contains(rejected.Problems, p => p.Contains(named, StringComparison.Ordinal));
    }

    [Fact]
    public void ANonAssembly_IsRejected()
    {
        var rejected = Assert.Throws<CilVerificationException>(() => CilModule.Load([0x4D, 0x5A, 1, 2, 3], CilHost.Standard()));

        Assert.Contains("not a valid .NET assembly", rejected.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AHostApi_IsUsable_OnlyWhereTheHostBindsIt()
    {
        var api = Guest.Compile("namespace Api { public static class World { public static int Score(int x) => 0; public static int Secret() => 0; } }");
        var image = Guest.Compile("public static class Program { public static int Run() => Api.World.Score(4) + 1; }", references: [api]);
        var unbound = Guest.Compile("public static class Program { public static int Run() => Api.World.Secret(); }", references: [api]);
        var host = CilHost.Standard().Method("Api.World::Score(System.Int32)", c => CilValue.I4(c.Int32(0) * 10));

        Assert.Equal(41, Guest.Interpret(CilModule.Load(image, host), typeof(int)));
        Assert.Contains("Api.World::Secret()", Assert.Throws<CilVerificationException>(() => CilModule.Load(unbound, host)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AGuestClass_DerivesFromAHostBaseClass_WhoseMembersSeeIt()
    {
        var api = Guest.Compile("namespace Api { public abstract class Behaviour { protected int Bonus => 0; protected void Add(int x) { } public virtual void Used() { } public virtual void Seen() { } } }");
        var image = Guest.Compile("""
            public sealed class Counter : Api.Behaviour
            {
                public int Step = 1;
                public void Bump() => Add(Bonus + Step);
                public override void Used() { base.Used(); Step = 2; }
            }
            public static class Program
            {
                public static int Run() { var c = new Counter(); c.Bump(); c.Bump(); Api.Behaviour b = c; b.Seen(); b.Used(); return c.Step; }
            }
            """, references: [api]);
        var added = new List<(string, int)>();
        var host = CilHost.Standard()
            .BaseClass("Api.Behaviour", "Used", "Seen")
            .Method("Api.Behaviour::get_Bonus()", _ => CilValue.I4(10))
            .Method("Api.Behaviour::Add(System.Int32)", c =>
            {
                added.Add((((CilObject)c.Object(0)!).Type.FullName, c.Int32(1))); // this is the guest's own object
                return default;
            });

        Assert.Equal(2, Guest.Interpret(CilModule.Load(image, host), typeof(int))); // its initializer ran, and its override through the base
        Assert.Equal([("Counter", 11), ("Counter", 11)], added);
        Assert.Contains("it uses Api.Behaviour", Assert.Throws<CilVerificationException>(() => CilModule.Load(image, CilHost.Standard())).Message, StringComparison.Ordinal);
    }
}
