// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.WebHost;

namespace Borealise.Engine.Browser.Tests;

/// <summary>What a browser game keeps between visits, on a page's storage that holds a given number of characters.</summary>
public sealed class StoredFilesTests : IDisposable
{
    private const string Progress = "Game/Saves/main.save.json";
    private readonly string _folder = Directory.CreateTempSubdirectory("brls-stored-").FullName;
    private readonly Dictionary<string, string> _page = [];
    private readonly List<string> _told = [];
    private readonly StoredFiles _files;
    private int _room = 5_000_000;
    private int _clock;

    public StoredFilesTests() => _files = new StoredFiles(_folder, Set, key => _page.Remove(key), _told.Add);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private bool Set(string key, string value)
    {
        if (_page.Where(p => p.Key != key).Sum(p => p.Value.Length) + value.Length > _room)
        {
            return false;
        }

        _page[key] = value;
        return true;
    }

    private void Write(string file, int bytes, byte fill)
    {
        var path = Path.Combine(_folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [.. Enumerable.Repeat(fill, bytes)]);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc).AddSeconds(++_clock));
    }

    private (int Length, byte Fill) Kept(string file)
    {
        var bytes = Convert.FromBase64String(_page[file]);
        return (bytes.Length, bytes[0]);
    }

    [Fact]
    public void ASaveThatGrowsTooLarge_KeepsItsLastGoodCopy_AndTheGameIsTold()
    {
        Write(Progress, 200 * 1024, 1);
        _files.Save();
        Assert.True(_files.KeepsSaves);

        Write(Progress, 300 * 1024, 2);
        _files.Save();
        _files.Save();
        Assert.Equal((200 * 1024, (byte)1), Kept(Progress));
        Assert.False(_files.KeepsSaves);
        Assert.Contains("300 KB", Assert.Single(_told), StringComparison.Ordinal);

        Write(Progress, 100 * 1024, 3); // small again
        _files.Save();
        Assert.Equal((100 * 1024, (byte)3), Kept(Progress));
        Assert.True(_files.KeepsSaves);
    }

    [Fact]
    public void WhenThePageIsFull_ASmallFilePushesNothingOut_AndIsStoredOnceThereIsRoom()
    {
        _room = 300_000;
        Write(Progress, 200 * 1024, 1);
        _files.Save();
        Write("Game/settings.json", 30 * 1024, 2);
        _files.Save();
        Assert.Equal((200 * 1024, (byte)1), Kept(Progress));
        Assert.DoesNotContain("Game/settings.json", _page.Keys);
        Assert.Contains("settings.json", Assert.Single(_told), StringComparison.Ordinal);
        Assert.True(_files.KeepsSaves);

        _room = 400_000; // another tab made room; the file itself does not change any more
        for (var i = 0; i < StoredFiles.PassesBeforeRetry; i++)
        {
            _files.Save();
        }

        Assert.Equal((30 * 1024, (byte)2), Kept("Game/settings.json"));
    }

    [Fact]
    public void AFileTheGameDeletes_GoesFromThePage_AndMakesRoomAtOnce()
    {
        _room = 300_000;
        Write("Game/old.dat", 200 * 1024, 1);
        _files.Save();
        Write(Progress, 100 * 1024, 2);
        _files.Save();
        Assert.False(_files.KeepsSaves);

        File.Delete(Path.Combine(_folder, "Game/old.dat"));
        _files.Save();
        _files.Save();
        Assert.Equal([Progress], _page.Keys);
        Assert.True(_files.KeepsSaves);
    }

    [Fact]
    public void ALargeCache_StaysInMemory_WithoutAWord()
    {
        Write("Game/covers.bin", 2 * 1024 * 1024, 1);
        _files.Save();
        Assert.Empty(_page);
        Assert.Empty(_told);
        Assert.True(_files.KeepsSaves);
    }
}
