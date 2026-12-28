// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Reflection;
using System.Reflection.Emit;
using Borealise.Engine.Audio;

namespace Borealise.Engine.Build.Tests;

public sealed class AndroidPermissionsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-permissions-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>A library whose only method calls <paramref name="method"/>.</summary>
    private void Library(string name, MethodInfo method)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(name), typeof(object).Assembly);
        var type = assembly.DefineDynamicModule(name).DefineType("Game.Code", TypeAttributes.Public);
        var code = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static, typeof(void), [typeof(IAudioDevice)]).GetILGenerator();
        code.Emit(OpCodes.Ldarg_0);
        code.Emit(OpCodes.Callvirt, method);
        code.Emit(OpCodes.Ret); // never run: only read
        type.CreateType();
        assembly.Save(Path.Combine(_root, name + ".dll"));
    }

    [Fact]
    public void AGameAsksOnlyForWhatItsCodeUses()
    {
        Assert.Equal(default, AndroidPermissions.Of(null));
        Library("Quiet", typeof(IAudioDevice).GetProperty(nameof(IAudioDevice.Outputs))!.GetMethod!);
        File.WriteAllText(Path.Combine(_root, "native.dll"), "not .NET");
        Library("Borealise.Engine.Anything", typeof(IAudioDevice).GetProperty(nameof(IAudioDevice.Capture))!.GetMethod!);
        Assert.Equal(default, AndroidPermissions.Of(_root)); // the engine itself can record: that is not the game's doing

        Library("Music", typeof(Application).GetProperty(nameof(Application.RunInBackground))!.SetMethod!);
        Assert.Equal(new AndroidPermissions(Microphone: false, Background: true), AndroidPermissions.Of(_root));
        Library("Voice", typeof(IAudioDevice).GetProperty(nameof(IAudioDevice.Capture))!.GetMethod!);
        Assert.Equal(new AndroidPermissions(Microphone: true, Background: true), AndroidPermissions.Of(_root));
    }
}
