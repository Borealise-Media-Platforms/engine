// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class FileManagerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mnvt-files-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void OnWindows_ExplorerSelectsAFile_AndOpensAFolder()
    {
        var file = Path.Combine(_folder, "a b.txt");
        File.WriteAllText(file, "");

        Assert.Equal(("explorer.exe", $"/select,\"{file}\""), (FileManager.Command(file, windows: true).FileName, FileManager.Command(file, windows: true).Arguments));
        Assert.Equal($"\"{_folder}\"", FileManager.Command(_folder, windows: true).Arguments);
    }

    [Fact]
    public void Elsewhere_XdgOpenShowsAFilesFolder()
    {
        var file = Path.Combine(_folder, "a b.txt");
        File.WriteAllText(file, "");
        var start = FileManager.Command(file, windows: false);

        Assert.Equal("xdg-open", start.FileName);
        Assert.Equal([_folder], start.ArgumentList);
    }
}
