// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-06.

using Microsoft.CodeAnalysis;

namespace MNVTEngine.Scripting.Cil.Tests;

/// <summary>The sandbox runs C# exactly as the runtime does: every program gives the same result both ways.</summary>
public sealed class ConformanceTests
{
    public static TheoryData<string, OptimizationLevel> Programs()
    {
        var data = new TheoryData<string, OptimizationLevel>();
        foreach (var name in GuestPrograms.All.Keys)
        {
            data.Add(name, OptimizationLevel.Release);
            data.Add(name, OptimizationLevel.Debug);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Programs))]
    public void AProgram_GivesWhatTheRuntimeGives(string name, OptimizationLevel optimization)
    {
        var image = Guest.Compile(GuestPrograms.All[name], optimization);
        var (expected, type) = Guest.Native(image);

        var actual = Guest.Interpret(CilModule.Load(image, CilHost.Standard()), type);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Statics_KeepTheirValues_BetweenCalls()
    {
        var module = Guest.Load("public static class Program { static int n; public static int Run() => ++n; }");

        Guest.Interpret(module, typeof(int));
        Guest.Interpret(module, typeof(int));

        Assert.Equal(3, Guest.Interpret(module, typeof(int)));
    }

    [Fact]
    public void AHost_CallsAGuestObject_ThroughItsVirtualMethods()
    {
        var module = Guest.Load("""
            public class Greeter { public string Who = "world"; public virtual string Greet() => "hello " + Who; }
            public class Loud : Greeter { public Loud(string who) { Who = who; } public override string Greet() => base.Greet().ToUpperInvariant() + "!"; }
            """);
        var loud = module.New(module.FindType("Loud")!, CilValue.Ref("pilot"));

        var greeting = module.Invoke(module.FindType("Greeter")!.FindMethod("Greet")!, CilValue.Ref(loud));

        Assert.Equal("HELLO PILOT!", greeting.Reference);
        Assert.Equal("pilot", loud["Who"].Reference);
    }
}
