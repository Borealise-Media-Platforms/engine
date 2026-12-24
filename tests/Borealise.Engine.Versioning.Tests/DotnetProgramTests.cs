// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

namespace Borealise.Engine.Versioning.Tests;

public sealed class DotnetProgramTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-dotnet-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(string name, params string[] sdks)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        File.WriteAllText(Path.Combine(folder, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"), "");
        foreach (var sdk in sdks)
        {
            Directory.CreateDirectory(Path.Combine(folder, "sdk", sdk));
        }

        return folder;
    }

    [Fact]
    public void TheFirstOneWithARecentSdk_IsTaken()
    {
        var (runtimeOnly, old, right, newer) = (Folder("runtime"), Folder("old", "8.0.400", "9.0.100"), Folder("right", "8.0.400", "10.0.301"), Folder("newer", "11.0.100"));
        Assert.Equal(right, Path.GetDirectoryName(DotnetProgram.Find([Path.Combine(_root, "gone"), "relative", runtimeOnly, old, right, newer], 10)));
        Assert.Equal(runtimeOnly, Path.GetDirectoryName(DotnetProgram.Find([runtimeOnly, old], 10))); // it says itself what is missing
        Assert.Equal("dotnet", DotnetProgram.Find([Path.Combine(_root, "gone")], 10));
    }

    [Fact]
    public void TheUsersOwnFolder_IsLookedAt_AfterThePath()
    {
        var home = OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "HOME";
        var folders = DotnetProgram.Folders(name => name == "PATH" ? $"/one{Path.PathSeparator}/two" : name == home ? _root : null).ToArray();
        Assert.Equal(["/one", "/two"], folders[..2]);
        Assert.Contains(OperatingSystem.IsWindows() ? Path.Combine(_root, "Microsoft", "dotnet") : Path.Combine(_root, ".dotnet"), folders);
    }
}
