// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>Synced fields and network calls turn into bytes and back, and bytes from the network cannot do more.</summary>
public sealed class SyncTests
{
    private const string Synced = "Net.SyncedAttribute";
    private const string Callable = "Net.CallableAttribute";

    private static readonly byte[] Api = Guest.Compile("""
        namespace Net
        {
            [System.AttributeUsage(System.AttributeTargets.Field)] public sealed class SyncedAttribute : System.Attribute { }
            [System.AttributeUsage(System.AttributeTargets.Method)] public sealed class CallableAttribute : System.Attribute { }
        }
        """);

    private static readonly byte[] Image = Guest.Compile("""
        using Net;
        public enum Mood : byte { Calm, Loud }
        public class Base { [Synced] public int Level; }
        public class Door : Base
        {
            [Synced] public bool Open;
            [Synced] public float Angle;
            [Synced] public string Label;
            [Synced] public Mood Mood;
            [Synced] public long[] History;
            public int Local;
            public string Log = "";
            [Callable] public void Knock(int times, string who) { Log += who + times; }
            [Callable] public void Reset() { Open = false; }
            public void Set() { Level = 3; Open = true; Angle = 12.5f; Label = "Zażółć"; Mood = Mood.Loud; History = new long[] { 1, long.MaxValue }; Local = 9; }
        }
        """, references: [Api]);

    private static (CilModule Module, CilType Door, CilSyncShape Shape) Load()
    {
        var module = CilModule.Load(Image, CilHost.Standard());
        var door = module.FindType("Door")!;
        return (module, door, CilSyncShape.Of(door, Synced, Callable));
    }

    [Fact]
    public void State_TheOwnerWrites_IsWhatTheOthersRead()
    {
        var (owner, ownerType, ownerShape) = Load();
        var mine = owner.New(ownerType);
        owner.Invoke(ownerType.FindMethod("Set")!, CilValue.Ref(mine));
        var (remote, remoteType, remoteShape) = Load();
        var theirs = remote.New(remoteType);

        Assert.True(remoteShape.TryReadState(theirs, ownerShape.WriteState(mine)));

        Assert.Equal(3, theirs["Level"].AsInt32);
        Assert.Equal(1, theirs["Open"].AsInt32);
        Assert.Equal(12.5, theirs["Angle"].AsDouble);
        Assert.Equal("Zażółć", theirs["Label"].Reference);
        Assert.Equal(1, theirs["Mood"].AsInt32);
        Assert.Equal(long.MaxValue, ((CilArray)theirs["History"].Reference!).Items[1].AsInt64);
        Assert.Equal(0, theirs["Local"].AsInt32);
    }

    [Fact]
    public void ACall_RunsTheSameMethod_WithTheSameArguments()
    {
        var (module, type, shape) = Load();
        var door = module.New(type);
        var bytes = shape.WriteCall(type.FindMethod("Knock")!, CilValue.I4(3), CilValue.Ref("Ann"));

        Assert.True(shape.TryReadCall(bytes, out var method, out var arguments));
        module.Invoke(method!, [CilValue.Ref(door), .. arguments]);

        Assert.Equal("Ann3", door["Log"].Reference);
    }

    [Fact]
    public void ACallWithoutArguments_IsRead_WhateverItsPlaceInTheList()
    {
        var image = Guest.Compile("using Net; public class Many { [Callable] public void A() { } [Callable] public void B() { } [Callable] public void C() { } [Callable] public void D(bool on) { } }", references: [Api]);
        var type = CilModule.Load(image, CilHost.Standard()).FindType("Many")!;
        var shape = CilSyncShape.Of(type, Synced, Callable);

        foreach (var method in shape.Callables)
        {
            Assert.True(shape.TryReadCall(shape.WriteCall(method, method.Name == "D" ? [CilValue.Bool(true)] : []), out var read, out _));
            Assert.Same(method, read);
        }

        Assert.False(shape.TryReadCall([5], out _, out _)); // there is no fifth
    }

    [Fact]
    public void ACallByName_TakesTheGuestsBoxedArguments_OnlyOfTheRightTypes()
    {
        var host = CilHost.Standard();
        byte[]? sent = null;
        CilSyncShape? shape = null;
        host.Method("Net.Wire::Send(System.Object,System.String,System.Object[])", c =>
        {
            sent = shape!.TryWriteCall(c.String(1)!, CilSlot.Reference(c[2]), out var call) ? call : null;
            return default;
        });
        var wire = Guest.Compile("namespace Net { public static class Wire { public static void Send(object script, string method, params object[] arguments) { } } }");
        var image = Guest.Compile("""
            using Net;
            public class Door
            {
                public string Log = "";
                [Callable] public void Knock(int times, string who) { Log += who + times; }
                public void Right() => Wire.Send(this, nameof(Knock), 2, "Bo");
                public void Wrong() => Wire.Send(this, nameof(Knock), 2.0f, "Bo");
                public void Missing() => Wire.Send(this, "Open");
            }
            """, references: [Api, wire]);
        var module = CilModule.Load(image, host);
        var type = module.FindType("Door")!;
        shape = CilSyncShape.Of(type, Synced, Callable);
        var door = module.New(type);

        foreach (var (method, works) in new[] { ("Wrong", false), ("Missing", false), ("Right", true) })
        {
            sent = null;
            module.Invoke(type.FindMethod(method)!, CilValue.Ref(door));
            Assert.Equal(works, sent is not null);
        }

        Assert.True(shape.TryReadCall(sent, out var knock, out var arguments));
        module.Invoke(knock!, [CilValue.Ref(door), .. arguments]);
        Assert.Equal("Bo2", door["Log"].Reference);
    }

    [Fact]
    public void AFieldThatCannotBeSent_RejectsTheShape()
    {
        var image = Guest.Compile("using Net; public class Bad { [Synced] public object Anything; [Callable] public int Answer() => 1; }", references: [Api]);
        var type = CilModule.Load(image, CilHost.Standard()).FindType("Bad")!;

        var rejected = Assert.Throws<CilVerificationException>(() => CilSyncShape.Of(type, Synced, Callable));

        Assert.Equal(2, rejected.Problems.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void MalformedState_ChangesNothing(int cut)
    {
        var (module, type, shape) = Load();
        var source = module.New(type);
        module.Invoke(type.FindMethod("Set")!, CilValue.Ref(source));
        var bytes = shape.WriteState(source);
        var target = module.New(type);

        Assert.False(shape.TryReadState(target, cut > 0 ? bytes.AsSpan(..^cut) : [.. bytes, 0]));

        Assert.Equal(0, target["Level"].AsInt32);
    }

    [Fact]
    public void ALengthLongerThanTheBytes_IsRefused_BeforeItIsAllocated()
    {
        var (module, type, shape) = Load();
        byte[] state = [3, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F];

        Assert.False(shape.TryReadState(module.New(type), state));
        Assert.False(shape.TryReadCall([0, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F], out _, out _));
        Assert.False(shape.TryReadCall([9], out _, out _));
    }

    [Fact]
    public void RandomBytes_NeverThrow()
    {
        var (module, type, shape) = Load();
        var target = module.New(type);
        var random = new Random(20261206);
        for (var round = 0; round < 20_000; round++)
        {
            var bytes = new byte[random.Next(0, 64)];
            random.NextBytes(bytes);
            shape.TryReadState(target, bytes);
            shape.TryReadCall(bytes, out _, out _);
        }
    }
}
