// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Mono.Cecil;
using Borealise.Engine.Obfuscation.Configuration;
using FieldAttributes = Mono.Cecil.FieldAttributes;
using MethodAttributes = Mono.Cecil.MethodAttributes;
using TypeAttributes = Mono.Cecil.TypeAttributes;

namespace Borealise.Engine.Build.Tests;

/// <summary>
/// A game keeps its own symbols from rename through an <c>obfuscation.json</c> rules file: the member names of a JSON
/// wire contract survive (a serializer in an engine assembly reads them by name), while the type and other code are
/// still renamed.
/// </summary>
public sealed class ObfuscationKeepRulesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-obf-keep-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void KeepRulesFile_PreservesTheNamedNamespacesMembers_AndStillRenamesTheRest()
    {
        var input = Directory.CreateDirectory(Path.Combine(_root, "in")).FullName;
        var assembly = Path.Combine(input, "Game.dll");
        WriteFixture(assembly);

        var rules = Path.Combine(_root, "obfuscation.json");
        File.WriteAllText(rules, """
            { "schemaVersion": 1, "rules": [
                { "namespace": "Wire", "member": "*", "features": ["rename"], "reason": "JSON contract" } ] }
            """);

        var outcome = GameObfuscation.Protect(
            assembly,
            [Path.GetDirectoryName(typeof(object).Assembly.Location)!],
            Path.Combine(_root, "out"),
            Path.Combine(_root, "reports"),
            new ObfuscationSettings { Strings = false, Seed = "keep-rules" },
            renameMemberTypes: new HashSet<string>(StringComparer.Ordinal) { "Wire.Contract", "Secret.Codec" }, // public fields count as serialized: kept unless listed here
            keepRulesFile: rules);

        Assert.True(outcome.Success, string.Join("\n", outcome.Errors));
        Assert.DoesNotContain("Wire.Contract::Value", outcome.MemberRenames.Keys); // kept: the serializer reads it by name
        Assert.Contains("Secret.Codec::Payload", outcome.MemberRenames.Keys);      // not covered by the rule: renamed
        Assert.Contains("Wire.Contract", outcome.TypeRenames.Keys);                // the type name is still obfuscated
    }

    // namespace Wire { public sealed class Contract { public string Value; } }
    // namespace Secret { public sealed class Codec { public string Payload; } }
    private static void WriteFixture(string path)
    {
        using var module = ModuleDefinition.CreateModule("Game", new ModuleParameters { Kind = ModuleKind.Dll, AssemblyResolver = new DefaultAssemblyResolver() });
        AddDataType(module, "Wire", "Contract", "Value");
        AddDataType(module, "Secret", "Codec", "Payload");
        module.Write(path);
    }

    private static void AddDataType(ModuleDefinition module, string ns, string name, string field)
    {
        var types = module.TypeSystem;
        var type = new TypeDefinition(ns, name, TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, types.Object);
        type.Fields.Add(new FieldDefinition(field, FieldAttributes.Public, types.String));

        var ctor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, types.Void);
        var il = ctor.Body.GetILProcessor();
        il.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0);
        il.Emit(Mono.Cecil.Cil.OpCodes.Call, new MethodReference(".ctor", types.Void, types.Object) { HasThis = true });
        il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
        type.Methods.Add(ctor);
        module.Types.Add(type);
    }
}
