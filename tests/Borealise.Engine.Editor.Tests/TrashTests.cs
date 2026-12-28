// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class TrashTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-trash-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void WhatIsDeleted_CanBeBroughtBack()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The Recycle Bin is the user's own: not for a test.");
        var before = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(_root, "data"));
        try
        {
            var file = Path.Combine(_root, "zażółć 1.png");
            var folder = Path.Combine(_root, "Rock");
            for (var i = 0; i < 2; i++)
            {
                File.WriteAllText(file, $"{i}");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
                Trash.Move([file, file + ".meta", folder], Path.Combine(_root, "Library", "Trash"));
                Assert.False(File.Exists(file) || Directory.Exists(folder));
            }

            var files = Path.Combine(_root, "data", "Trash", "files");
            Assert.Equal("0", File.ReadAllText(Path.Combine(files, "zażółć 1.png")));
            Assert.Equal("1", File.ReadAllText(Path.Combine(files, "zażółć 1 2.png")));
            Assert.Equal("a", File.ReadAllText(Path.Combine(files, "Rock 2", "a.txt")));
            var info = File.ReadAllLines(Path.Combine(_root, "data", "Trash", "info", "zażółć 1 2.png.trashinfo"));
            Assert.Equal("[Trash Info]", info[0]);
            Assert.Equal(file, Uri.UnescapeDataString(info[1]["Path=".Length..]));

            File.WriteAllText(file, "x");
            File.WriteAllText(Path.Combine(_root, "blocked"), "");
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(_root, "blocked")); // no trash to be had
            Trash.Move([file], Path.Combine(_root, "Library", "Trash"));
            Assert.Equal("x", File.ReadAllText(Path.Combine(_root, "Library", "Trash", "zażółć 1.png")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", before);
        }
    }
}
