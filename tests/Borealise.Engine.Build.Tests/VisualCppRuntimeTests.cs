// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Text;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

/// <summary>The Visual C++ runtime next to the native libraries that import it, with hand-made libraries.</summary>
public sealed class VisualCppRuntimeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-vc-").FullName;

    private string Native => Path.Combine(_root, "game", GamePackage.NativeFolder);

    private string Chromium => Path.Combine(_root, "game", GamePackager.ChromiumFolder);

    private string Source => Path.Combine(_root, "vc");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Imports_AreReadFromTheImportTable()
    {
        Library(Native, "glfw3.dll", "KERNEL32.dll", "VCRUNTIME140.dll");
        Library(Native, "vma.dll");

        Assert.Equal(["KERNEL32.dll", "VCRUNTIME140.dll"], VisualCppRuntime.Imports(Path.Combine(Native, "glfw3.dll")));
        Assert.Empty(VisualCppRuntime.Imports(Path.Combine(Native, "vma.dll")));
    }

    [Fact]
    public void TheRuntime_ShipsNextToEveryLibraryThatNeedsIt_WithWhatItNeedsItself()
    {
        Library(Native, "soft_oal.dll", "MSVCP140.dll", "api-ms-win-crt-heap-l1-1-0.dll");
        Library(Chromium, "CefSharp.Core.Runtime.dll", "VCRUNTIME140.dll");
        Library(Source, "msvcp140.dll", "VCRUNTIME140.dll", "VCRUNTIME140_1.dll", "KERNEL32.dll");
        Library(Source, "vcruntime140.dll", "KERNEL32.dll");
        Library(Source, "vcruntime140_1.dll", "VCRUNTIME140.dll");
        Library(Source, "vccorlib140.dll");

        Assert.Empty(VisualCppRuntime.Ship(Path.Combine(_root, "game"), Source));

        Assert.Equal(["msvcp140.dll", "soft_oal.dll", "vcruntime140.dll", "vcruntime140_1.dll"], Names(Native));
        Assert.Equal(["CefSharp.Core.Runtime.dll", "vcruntime140.dll"], Names(Chromium));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // a folder without the files
    public void WithoutTheRuntime_TheBuildWarns(bool emptyFolder)
    {
        Directory.CreateDirectory(Source);
        Library(Native, "glfw3.dll", "VCRUNTIME140.dll");
        Library(Native, "soft_oal.dll", "MSVCP140.dll", "VCRUNTIME140.dll");

        var warning = Assert.Single(VisualCppRuntime.Ship(Path.Combine(_root, "game"), emptyFolder ? Source : null));

        Assert.Equal(("BRLB414", false), (warning.Code, new[] { warning }.HasErrors()));
        Assert.Contains("glfw3.dll, soft_oal.dll need msvcp140.dll, vcruntime140.dll,", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AGameThatDoesNotNeedIt_GetsNeitherTheRuntimeNorAWarning()
    {
        Library(Native, "vma.dll", "KERNEL32.dll", "msvcp_win.dll");

        Assert.Empty(VisualCppRuntime.Ship(Path.Combine(_root, "game"), null));
        Assert.Equal(["vma.dll"], Names(Native));
    }

    [Fact]
    public void TheEnginesOwnWindowsLibraries_NeedNoRuntime_AndAreThePackagesVersions()
    {
        var folder = EngineLocation.WindowsLibraries(EngineLocation.FindRoot());
        Assert.Equal(["glfw3.dll", "soft_oal.dll"], Directory.GetFiles(folder, "*.dll").Select(Path.GetFileName).Order(StringComparer.Ordinal));

        foreach (var library in Directory.GetFiles(folder, "*.dll"))
        {
            Directory.CreateDirectory(Native);
            File.Copy(library, Path.Combine(Native, Path.GetFileName(library)));
        }

        Assert.Empty(VisualCppRuntime.Ship(Path.Combine(_root, "game"), null));

        var versions = System.Xml.Linq.XDocument.Load(Path.Combine(EngineLocation.FindRoot(), "Directory.Packages.props")).Descendants("PackageVersion").ToDictionary(p => (string)p.Attribute("Include")!, p => (string)p.Attribute("Version")!);
        Assert.Contains($"OpenAL Soft {versions["Silk.NET.OpenAL.Soft.Native"]},", File.ReadAllText(Path.Combine(folder, "README.md")), StringComparison.Ordinal);
        Assert.Equal("2.23.0", versions["Silk.NET.Windowing.Glfw"]); // brings GLFW 3.4: with another version, look at its Ultz.Native.GLFW
    }

    [Fact]
    public void OwnLibraries_ReplaceOnlyWhatTheGameHas()
    {
        Library(Native, "glfw3.dll", "VCRUNTIME140.dll");
        Library(Source, "glfw3.dll", "KERNEL32.dll");
        Library(Source, "soft_oal.dll", "KERNEL32.dll");

        GamePackager.UseOwnWindowsLibraries(Path.Combine(_root, "game"), Source);

        Assert.Equal(["glfw3.dll"], Names(Native));
        Assert.Equal(["KERNEL32.dll"], VisualCppRuntime.Imports(Path.Combine(Native, "glfw3.dll")));
    }

    private static IEnumerable<string?> Names(string folder) => Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal);

    /// <summary>The least of an x64 DLL: headers and one section holding the import table and the names it points to.</summary>
    private static void Library(string folder, string name, params string[] imports)
    {
        const int headers = 0x200, section = 0x1000, optionalHeader = 240;
        var body = new MemoryStream();
        var names = (imports.Length + 1) * 20;
        using (var writer = new BinaryWriter(body, Encoding.ASCII, leaveOpen: true))
        {
            var at = names;
            foreach (var import in imports)
            {
                writer.Write(new byte[12]);
                writer.Write(section + at);
                writer.Write(0);
                at += import.Length + 1;
            }

            writer.Write(new byte[20]);
            foreach (var import in imports)
            {
                writer.Write(Encoding.ASCII.GetBytes(import + "\0"));
            }

            writer.Write(new byte[0x200 - (body.Length % 0x200)]);
        }

        var file = new byte[headers + body.Length];
        using (var writer = new BinaryWriter(new MemoryStream(file)))
        {
            void At(int offset) => writer.BaseStream.Position = offset;
            writer.Write((ushort)0x5A4D);
            At(0x3C);
            writer.Write(0x80);
            At(0x80);
            writer.Write(0x4550);
            writer.Write((ushort)0x8664);
            writer.Write((ushort)1); // sections
            At(0x94);
            writer.Write((ushort)optionalHeader);
            writer.Write((ushort)0x2022); // an executable image, a DLL
            writer.Write((ushort)0x20B);
            At(0x98 + 32);
            writer.Write(section); // section and file alignment
            writer.Write(0x200);
            At(0x98 + 56);
            writer.Write(section * 2); // image and header size
            writer.Write(headers);
            At(0x98 + 108);
            writer.Write(16); // directories; the second is the import table
            At(0x98 + 120);
            writer.Write(imports.Length == 0 ? 0 : section);
            writer.Write(imports.Length == 0 ? 0 : names);
            At(0x98 + optionalHeader);
            writer.Write(Encoding.ASCII.GetBytes(".rdata\0\0"));
            writer.Write((int)body.Length);
            writer.Write(section);
            writer.Write((int)body.Length);
            writer.Write(headers);
        }

        body.ToArray().CopyTo(file, headers);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, name), file);
    }
}
