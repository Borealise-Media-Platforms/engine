// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>A guest that misbehaves is stopped with a fault the host can handle, and the module keeps working.</summary>
public sealed class FaultTests
{
    [Theory]
    [InlineData("while (true) { }", CilFaultKind.Budget)]
    [InlineData("Run();", CilFaultKind.Budget)]
    [InlineData("var a = new int[50_000_000];", CilFaultKind.Budget)]
    [InlineData("var s = \"ab\"; for (int i = 0; i < 40; i++) s += s;", CilFaultKind.Budget)]
    [InlineData("for (int i = 0; i < 100_000; i++) { var a = new int[1000]; }", CilFaultKind.Budget)]
    [InlineData("string? s = null; var n = s!.Length;", CilFaultKind.NullReference)]
    [InlineData("var a = new int[3]; a[3] = 1;", CilFaultKind.IndexOutOfRange)]
    [InlineData("object o = \"text\"; var n = (Program)o;", CilFaultKind.InvalidCast)]
    [InlineData("object o = 5; var n = (long)o;", CilFaultKind.InvalidCast)]
    [InlineData("int zero = 0; var n = 1 / zero;", CilFaultKind.Arithmetic)]
    [InlineData("int big = int.MaxValue; var n = checked(big + 1);", CilFaultKind.Arithmetic)]
    [InlineData("int n = -1; var a = new int[n];", CilFaultKind.Arithmetic)]
    [InlineData("var x = \"abc\".Substring(5);", CilFaultKind.Argument)]
    [InlineData("while (true) { try { while (true) { } } catch { } }", CilFaultKind.Budget)]
    [InlineData("try { Run(); } catch { }", CilFaultKind.Budget)]
    [InlineData("try { } finally { while (true) { } }", CilFaultKind.Budget)]
    [InlineData("try { var a = new int[50_000_000]; } catch (System.Exception) { }", CilFaultKind.Budget)]
    [InlineData("throw new System.InvalidOperationException(\"no\");", CilFaultKind.Unhandled)]
    [InlineData("var l = new System.Collections.Generic.List<int>(); while (true) l.Add(1);", CilFaultKind.Budget)]
    [InlineData("var l = new System.Collections.Generic.List<int> { 1, 2, 3 }; try { l.Sort((x, y) => { while (true) { } }); } catch (System.Exception) { }", CilFaultKind.Budget)]
    [InlineData("var s = $\"{1}\"; while (true) s = $\"{s}{s}\";", CilFaultKind.Budget)]
    [InlineData("new System.Collections.Generic.Queue<int>().Dequeue();", CilFaultKind.Unhandled)]
    [InlineData("foreach (var n in Forever()) { }", CilFaultKind.Budget)]
    public void AMisbehavingCall_Faults_AndTheModuleStillRuns(string body, CilFaultKind kind)
    {
        var module = Guest.Load($$"""
            public class Program
            {
                public static void Run() { {{body}} }
                public static int Fine() => 7;
                static System.Collections.Generic.IEnumerable<int> Forever() { while (true) yield return 1; }
            }
            """);

        var fault = Assert.Throws<CilRuntimeException>(() => module.Invoke(module.FindType("Program")!.FindMethod("Run")!));

        Assert.Equal(kind, fault.Kind);
        Assert.Matches(@"^Program(\+<>c)?::<?Run", fault.Method!); // the guest method that faulted: Run, or a lambda inside it
        Assert.Equal(7, module.Invoke(module.FindType("Program")!.FindMethod("Fine")!).AsInt32);
    }

    [Fact]
    public void AnUncaughtGuestException_ReachesTheHost_WithItsObject()
    {
        var module = Guest.Load("""
            public class Lost : System.Exception { public int Code = 3; public Lost() : base("lost it") { } }
            public static class Program { public static void Run() { try { throw new Lost(); } finally { } } }
            """);

        var fault = Assert.Throws<CilRuntimeException>(() => module.Invoke(module.FindType("Program")!.FindMethod("Run")!));

        Assert.Equal(CilFaultKind.Unhandled, fault.Kind);
        Assert.Contains("Lost: lost it", fault.Message, StringComparison.Ordinal);
        Assert.Equal(3, fault.GuestException!["Code"].AsInt32);
    }

    [Fact]
    public void AKeyThatChangesItsDictionary_FromItsEquality_IsRefused()
    {
        var module = Guest.Load("""
            using System.Collections.Generic;
            public class Sneaky
            {
                public static Dictionary<Sneaky, int> Map = new Dictionary<Sneaky, int>();
                public override int GetHashCode() { Map[new Sneaky()] = 1; return 1; }
                public override bool Equals(object o) => false;
            }
            public static class Program { public static void Run() => Sneaky.Map[new Sneaky()] = 0; }
            """);

        var fault = Assert.Throws<CilRuntimeException>(() => module.Invoke(module.FindType("Program")!.FindMethod("Run")!));

        Assert.Equal(CilFaultKind.Unhandled, fault.Kind);
        Assert.Contains("exclusive access", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AClassThatIsItsOwnBase_IsRejected()
    {
        var image = Guest.Compile("public class Loop : Middle { } public class Middle { }");
        using (var pe = new PEReader(new MemoryStream(image)))
        {
            var md = pe.GetMetadataReader();
            var middle = md.TypeDefinitions.First(h => md.GetString(md.GetTypeDefinition(h).Name) == "Middle");
            var loop = md.TypeDefinitions.First(h => md.GetString(md.GetTypeDefinition(h).Name) == "Loop");
            var row = Patch.TypeDefRow(pe, md, middle);
            var extends = Patch.TypeDefOrRef(loop);
            image[row.Offset] = (byte)extends; // Middle now extends Loop, which extends Middle
            if (row.Wide)
            {
                image[row.Offset + 1] = (byte)(extends >> 8);
            }
        }

        var rejected = Assert.Throws<CilVerificationException>(() => CilModule.Load(image, CilHost.Standard()));

        Assert.Contains(rejected.Problems, p => p.Contains("cycle", StringComparison.Ordinal));
    }

    [Fact]
    public void AFinallyInsideItsOwnTry_IsRejected()
    {
        var image = Guest.Compile("public static class Program { static int x; public static void Run() { try { x++; } finally { x--; } } }");
        var il = Body(image, "Run");
        var size = BitConverter.ToInt32(image, il - 8); // the fat header's code size
        var clause = ((il + size + 3) & ~3) + 4;        // a small exception section: its header, then the first clause
        Assert.Equal(2, image[clause]);                 // a finally clause
        image[clause + 5] = image[clause + 2];          // the handler now starts where the try does, inside it
        image[clause + 6] = image[clause + 3];
        image[clause + 7] = image[clause + 4];          // and spans it

        var rejected = Assert.Throws<CilVerificationException>(() => CilModule.Load(image, CilHost.Standard()));

        Assert.Contains(rejected.Problems, p => p.Contains("line up", StringComparison.Ordinal));
    }

    [Fact]
    public void BrokenIl_IsRejected_BeforeItRuns()
    {
        var image = Guest.Compile("public static class Program { public static int Run() => 1234567; }");
        var il = Body(image, "Run");
        image[il] = 0x00; // ldc.i4 becomes nop, and its operand four stray opcodes

        Assert.Throws<CilVerificationException>(() => CilModule.Load(image, CilHost.Standard()));
    }

    /// <summary>
    /// Random corruption of method bodies and metadata never gets past the sandbox: it is rejected, or it runs and
    /// faults, or it runs. Nothing else escapes, and nothing hangs.
    /// </summary>
    [Theory]
    [InlineData("algorithms")]
    [InlineData("classes")]
    [InlineData("structs")]
    [InlineData("enums and switches")]
    [InlineData("exceptions")]
    [InlineData("generics")]
    [InlineData("delegates")]
    [InlineData("collections")]
    [InlineData("iterators")]
    [InlineData("async")]
    public async Task CorruptedAssemblies_NeverEscapeTheSandbox(string program)
    {
        var original = Guest.Compile(GuestPrograms.All[program]);
        var random = new Random(20261206);
        var limits = new CilLimits { MaxInstructions = 200_000 };
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("BRLS_CIL_FUZZ_ROUNDS"), out var n) ? n : 1500;
        var from = int.TryParse(Environment.GetEnvironmentVariable("BRLS_CIL_FUZZ_FROM"), out var f) ? f : 0; // replays one failing round
        for (var round = 0; round < rounds; round++)
        {
            var image = (byte[])original.Clone();
            for (var flips = random.Next(1, 4); flips > 0; flips--)
            {
                image[random.Next(image.Length)] = (byte)random.Next(256);
            }

            if (round < from)
            {
                continue;
            }

            var attempt = Task.Run(() =>
            {
                try
                {
                    var module = CilModule.Load(image, CilHost.Standard(), limits);
                    if (module.FindType("Program")?.FindMethod("Run", 0) is { IsStatic: true } run)
                    {
                        module.Invoke(run);
                    }
                }
                catch (CilVerificationException)
                {
                }
                catch (CilRuntimeException)
                {
                }
            }, TestContext.Current.CancellationToken);
            var finished = await Task.WhenAny(attempt, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)) == attempt;
            Assert.True(finished, $"Round {round} of {program} hangs.");
            await attempt;
        }
    }

    private static int Body(byte[] image, string method)
    {
        using var pe = new PEReader(new MemoryStream(image));
        var md = pe.GetMetadataReader();
        var handle = md.MethodDefinitions.First(h => md.GetString(md.GetMethodDefinition(h).Name) == method);
        var rva = md.GetMethodDefinition(handle).RelativeVirtualAddress;
        var section = pe.PEHeaders.SectionHeaders.First(s => rva >= s.VirtualAddress && rva < s.VirtualAddress + s.VirtualSize);
        var offset = rva - section.VirtualAddress + section.PointerToRawData;
        return offset + ((image[offset] & 3) == 2 ? 1 : 12); // after a tiny or a fat method header
    }
}
