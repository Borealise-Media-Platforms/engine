// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class RecoveryStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-recovery-").FullName;

    private string Kept => Path.Combine(_root, "Library", "Recovery", "unsaved.json");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>As if the editor that wrote it were gone.</summary>
    private void Die() => File.WriteAllText(Kept, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Kept), "\"Process\":\\d+", "\"Process\":-1"));

    [Fact]
    public void WorkOfAnEditorThatWentDown_IsPutBack_AndWhatWasThereIsKept()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), "old");
        var store = new RecoveryStore(_root);
        UnsavedText[] work = [new("Assets/Main.brls", "zażółć"), new("Assets/UI/New.brlsui", "menu"), new("../outside.txt", "no")];
        Assert.True(store.Keep(work));
        Assert.False(store.Keep([.. work])); // the same again
        Assert.Null(new RecoveryStore(_root).Find()); // this editor runs: a second one of the same project leaves it alone
        Die();

        var next = new RecoveryStore(_root);
        var found = next.Find()!;
        Assert.Equal(work, found.Files);
        next.PutBack(found);
        Assert.Equal("zażółć", File.ReadAllText(Path.Combine(_root, "Assets", "Main.brls")));
        Assert.Equal("menu", File.ReadAllText(Path.Combine(_root, "Assets", "UI", "New.brlsui")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(next.Before, "Assets", "Main.brls")));
        Assert.False(File.Exists(Path.Combine(_root, "..", "outside.txt")));
        Assert.Null(next.Find());
    }

    [Fact]
    public void ATextThatDoesNotFit_IsPutAside_AndItsFileStays()
    {
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), "good");
        var store = new RecoveryStore(_root);
        store.Keep([new("Game.brlsproj", "bad"), new("a.cs", "1")]);
        Die();
        var next = new RecoveryStore(_root);
        Assert.Equal(["a.cs"], next.PutBack(next.Find()!, f => f.Text != "bad").Select(f => f.File));
        Assert.Equal("good", File.ReadAllText(Path.Combine(_root, "Game.brlsproj")));
        Assert.Equal("bad", File.ReadAllText(Path.Combine(next.Refused, "Game.brlsproj")));
    }

    [Fact]
    public void AProperEnd_LeavesNothing_AndUnwantedWorkIsOnlyPutAside()
    {
        var store = new RecoveryStore(_root);
        store.Keep([new("a.cs", "1")]);
        store.Keep([]); // everything was saved
        Assert.False(File.Exists(Kept));
        store.Keep([new("a.cs", "2")]);
        Die();
        var next = new RecoveryStore(_root);
        next.Clear(); // it wrote nothing itself
        Assert.NotNull(next.Find());
        next.PutAside();
        Assert.Null(next.Find());
        Assert.Contains("2", File.ReadAllText(next.Older), StringComparison.Ordinal);
        File.WriteAllText(Kept, "{ half a fi");
        Assert.Null(next.Find());
    }

    [Fact]
    public void AFileChangedOutside_IsReadAgain_UnlessThereIsUnsavedWork_AndIsNeverLost()
    {
        var file = Path.Combine(_root, "Hud.brlsui");
        UILayoutDocument.CreateNew(file);
        var document = new UILayoutDocument(file, _ => null);
        var first = File.ReadAllText(file);
        Assert.Equal(OutsideChange.None, document.CheckDisk());

        var clock = DateTime.UtcNow;
        void Outside(string text)
        {
            File.WriteAllText(file, text);
            File.SetLastWriteTimeUtc(file, clock = clock.AddSeconds(5)); // clocks of file systems are coarse
        }

        Outside(first.Replace("\"Root\"", "\"Pulled\"", StringComparison.Ordinal));
        Assert.Equal(OutsideChange.Reloaded, document.CheckDisk());
        Assert.Equal(("Pulled", false), (document.Root.Name, document.IsDirty));
        document.Undo();
        Assert.Equal("Root", document.Root.Name);
        document.Redo();

        Outside("<<<<<<< HEAD");
        Assert.Equal(OutsideChange.Broken, document.CheckDisk());
        Assert.Equal("Pulled", document.Root.Name);

        document.Root.Name = "Mine";
        document.Commit();
        Outside(first);
        Assert.Equal(OutsideChange.KeptMine, document.CheckDisk());
        Assert.Equal(OutsideChange.None, document.CheckDisk()); // said once
        var copy = document.Disk.KeepOther(file, _root)!;
        document.Save();
        Assert.Equal(first, File.ReadAllText(copy));
        Assert.Contains("Mine", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Null(document.Disk.KeepOther(file, _root));
        Assert.Equal(OutsideChange.None, document.CheckDisk());
    }
}
