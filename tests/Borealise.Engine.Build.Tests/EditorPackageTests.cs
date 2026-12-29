// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Bundles;
using Borealise.Engine.IO.Packages;
using Borealise.Engine.Runtime;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build.Tests;

/// <summary>Editor packages: what may be packaged, and importing, upgrading and refusing them.</summary>
public sealed class EditorPackageTests : IDisposable
{
    private const string AssetGuid = "6b1d0c2e-5a77-4c21-9a3e-0b5f1f7f0001";
    private readonly string _root = Directory.CreateTempSubdirectory("brls-editor-package-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void APackage_RoundTrips_AndIsNotAContentBundle()
    {
        var file = WritePackage("Kit", "1.0");

        using (var package = EditorPackageFile.Open(file))
        {
            Assert.Equal(new EditorPackageManifest("Kit", "1.0", "A kit"), package.Manifest);
            Assert.Equal(["Assets/Kit/Tile.png", "Assets/Kit/Tile.png.meta", "Editor/Kit/KitWindow.cs", "Scripts/Kit/KitComponent.cs"],
                package.Entries.Select(e => e.Area + "/" + e.Path));
            Assert.Equal("class KitComponent {}", System.Text.Encoding.UTF8.GetString(package.Read(package.Entries.Single(e => e.Area == "Scripts"))));
        }

        Assert.Throws<ContentBundleException>(() => ContentBundleFile.Open(file).Dispose()); // code: never loaded by a game
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("missing.brlsbundle")]
    [InlineData("bad|name.brlsbundle")]
    public void OpeningNoFile_IsAPackageProblem_NotACrash(string name)
    {
        var file = name.Trim().Length == 0 ? name : Path.Combine(_root, name);

        var error = Assert.Throws<EditorPackageException>(() => EditorPackageFile.Open(file).Dispose());

        Assert.Single(error.Problems);
    }

    [Fact]
    public void Packages_KeepToTheirFolders_AndCarryNoProjects()
    {
        var source = Path.Combine(_root, "bad");
        Write(source, "Scripts/Other/Stray.cs", "class Stray {}");
        Write(source, "Scripts/Kit/Kit.csproj", "<Project />");
        Write(source, "Editor/Kit/run.ps1", "rm -r /");

        var error = Assert.Throws<EditorPackageException>(() => EditorPackageFile.Write(source, new EditorPackageManifest("Kit", "1"), Path.Combine(_root, "bad.brlsbundle")));

        Assert.Contains(error.Problems, p => p.Contains("Scripts/Other/Stray.cs", StringComparison.Ordinal));
        Assert.Contains(error.Problems, p => p.Contains("Kit.csproj", StringComparison.Ordinal));
        Assert.Contains(error.Problems, p => p.Contains("run.ps1", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(_root, "bad.brlsbundle")));
        Assert.Throws<EditorPackageException>(() => EditorPackageFile.Write(source, new EditorPackageManifest("../Kit", "1"), Path.Combine(_root, "x.brlsbundle")));
    }

    [Fact]
    public void AHandMadePackage_WithPathsOutsideItsFolders_IsRefused()
    {
        var file = Path.Combine(_root, "evil.brlsbundle");
        using (var writer = new PackageWriter(file, new PackageWriterOptions(Guid.NewGuid(), Guid.NewGuid())))
        {
            writer.Add("bundle.json", System.Text.Encoding.UTF8.GetBytes("""{ "schemaVersion": 1, "kind": "brls.package", "name": "Kit", "version": "1" }"""));
            writer.Add("Scripts/Elsewhere/Evil.cs", [1]);
            writer.Add("Other/Kit/x.txt", [1]);
            writer.Complete();
        }

        var error = Assert.Throws<EditorPackageException>(() => EditorPackageFile.Open(file).Dispose());
        Assert.Equal(2, error.Problems.Count);
    }

    [Fact]
    public void Import_PlacesEachArea_CreatesTheEditorProject_AndUpgradesCleanly()
    {
        var project = NewProject();
        using (var package = EditorPackageFile.Open(WritePackage("Kit", "1.0", extraScript: true)))
        {
            var plan = EditorPackageImporter.Plan(project, package);
            Assert.True(plan.CanImport, string.Join("\n", plan.Problems));
            Assert.True(plan.HasCode);
            Assert.True(plan.CreatesEditorProject);
            Assert.Null(plan.InstalledVersion);
            EditorPackageImporter.Import(project, package, _root);
        }

        Assert.True(File.Exists(Path.Combine(project.RootDirectory, "Assets", "Kit", "Tile.png.meta")));
        Assert.True(File.Exists(Path.Combine(project.RootDirectory, "Scripts", "Kit", "KitComponent.cs")));
        Assert.True(File.Exists(Path.Combine(project.RootDirectory, "Scripts", "Kit", "Old.cs")));
        Assert.True(File.Exists(Path.Combine(project.RootDirectory, "Editor", "Kit", "KitWindow.cs")));
        var editorProject = Path.Combine(project.RootDirectory, "Editor", "Game.Editor.csproj");
        Assert.Contains("../Scripts/Game.Scripts.csproj", File.ReadAllText(editorProject), StringComparison.Ordinal);
        Assert.Contains("Borealise.Engine.Editor.Extensions", File.ReadAllText(editorProject), StringComparison.Ordinal);
        var reloaded = GameProject.Load(project.ProjectFile);
        Assert.Equal("Editor/Game.Editor.csproj", reloaded.Scripts!.EditorProject);
        Assert.Equal("T", JObject.Parse(File.ReadAllText(project.ProjectFile)).Value<string>("name")); // the rest of the file is kept

        // 2.0 drops a file: it is removed; the project's own files are never touched.
        File.WriteAllText(Path.Combine(project.RootDirectory, "Scripts", "Mine.cs"), "class Mine {}");
        using (var upgrade = EditorPackageFile.Open(WritePackage("Kit", "2.0")))
        {
            var plan = EditorPackageImporter.Plan(reloaded, upgrade);
            Assert.Equal("1.0", plan.InstalledVersion);
            Assert.False(plan.CreatesEditorProject);
            Assert.Equal(["Scripts/Kit/Old.cs"], plan.Removed);
            Assert.DoesNotContain(plan.Files, f => f.ReplacesOtherFile);
            EditorPackageImporter.Import(reloaded, upgrade, _root);
        }

        Assert.False(File.Exists(Path.Combine(project.RootDirectory, "Scripts", "Kit", "Old.cs")));
        Assert.True(File.Exists(Path.Combine(project.RootDirectory, "Scripts", "Mine.cs")));
        Assert.Equal("2.0", JObject.Parse(File.ReadAllText(Path.Combine(project.RootDirectory, "ProjectSettings", "Packages", "Kit.json"))).Value<string>("version"));
    }

    private static string Of(GameProject project, string relative) => File.ReadAllText(Path.Combine(project.RootDirectory, relative));

    private void Install(GameProject project, string version, params (string File, string Text)[] files)
    {
        using var package = EditorPackageFile.Open(Package(version, files));
        EditorPackageImporter.Import(project, package, _root);
    }

    private string Package(string version, params (string File, string Text)[] files)
    {
        var source = Path.Combine(_root, "src-" + Guid.NewGuid().ToString("N"));
        foreach (var (file, text) in files)
        {
            Write(source, file, text);
        }

        return EditorPackageFile.Write(source, new EditorPackageManifest("Kit", version, "A kit"), source + ".brlsbundle");
    }

    [Fact]
    public void ANewerVersion_KeepsWhatIChanged_AndSaysSo()
    {
        var project = NewProject();
        Install(project, "1", ("Assets/Kit/both.txt", "one\ntwo\n"), ("Assets/Kit/mine.txt", "one"), ("Assets/Kit/theirs.txt", "one\ntwo\n"), ("Assets/Kit/gone.txt", "one"), ("Assets/Kit/gone-changed.txt", "one"), ("Assets/Kit/deleted.txt", "one"));
        Write(project.RootDirectory, "Assets/Kit/both.txt", "my own");
        Write(project.RootDirectory, "Assets/Kit/mine.txt", "my own");
        Write(project.RootDirectory, "Assets/Kit/theirs.txt", "one\r\ntwo\r\n"); // git changed the line ends, not me
        Write(project.RootDirectory, "Assets/Kit/gone-changed.txt", "my own");
        File.Delete(Path.Combine(project.RootDirectory, "Assets/Kit/deleted.txt"));
        var next = Package("2", ("Assets/Kit/both.txt", "new"), ("Assets/Kit/mine.txt", "one"), ("Assets/Kit/theirs.txt", "new"), ("Assets/Kit/deleted.txt", "new"));

        using (var package = EditorPackageFile.Open(next))
        {
            var plan = EditorPackageImporter.Plan(project, package);
            Assert.Equal(["Assets/Kit/both.txt", "Assets/Kit/deleted.txt"], plan.Files.Where(f => f.Question is not null).Select(f => f.Target));
            Assert.Equal(["Assets/Kit/both.txt", "Assets/Kit/deleted.txt", "Assets/Kit/mine.txt"], plan.Files.Where(f => f.KeepsMine).Select(f => f.Target));
            Assert.Equal(["Assets/Kit/gone.txt"], plan.Removed);
            Assert.Equal(["Assets/Kit/gone-changed.txt"], plan.Kept);
            EditorPackageImporter.Import(project, package, _root);
        }

        Assert.Equal(("my own", "my own", "new", "my own"), (Of(project, "Assets/Kit/both.txt"), Of(project, "Assets/Kit/mine.txt"), Of(project, "Assets/Kit/theirs.txt"), Of(project, "Assets/Kit/gone-changed.txt")));
        Assert.False(File.Exists(Path.Combine(project.RootDirectory, "Assets/Kit/deleted.txt")));
        Assert.False(File.Exists(Path.Combine(project.RootDirectory, "Assets/Kit/gone.txt")));

        // The same again, this time with the package's files: what was mine is in Library/Recovery.
        using (var package = EditorPackageFile.Open(Package("3", ("Assets/Kit/both.txt", "newer"), ("Assets/Kit/mine.txt", "one"), ("Assets/Kit/deleted.txt", "newer"))))
        {
            string[] taken = ["Assets/Kit/both.txt", "Assets/Kit/deleted.txt"];
            EditorPackageImporter.Import(project, package, _root, taken);
        }

        Assert.Equal(("newer", "newer", "my own"), (Of(project, "Assets/Kit/both.txt"), Of(project, "Assets/Kit/deleted.txt"), Of(project, "Assets/Kit/mine.txt")));
        var kept = Directory.GetFiles(Path.Combine(project.RootDirectory, "Library", "Recovery", "Packages"), "both.txt", SearchOption.AllDirectories);
        Assert.Contains(kept, f => File.ReadAllText(f) == "my own");
    }

    [Fact]
    public void AMetaTheEditorFilledIn_IsNotAChange_ButASettingOfMineIs()
    {
        const string meta = $$"""{ "schemaVersion": 1, "guid": "{{AssetGuid}}" }""";
        var project = NewProject();
        Install(project, "1", ("Assets/Kit/Tile.png", "png"), ("Assets/Kit/Tile.png.meta", meta));
        var importer = EngineImporters.All().First(i => i.Extensions.Contains(".png"));
        var path = Path.Combine(project.RootDirectory, "Assets/Kit/Tile.png.meta");
        var filled = JObject.Parse(meta);
        filled["settings"] = importer.NormalizeSettings([], []);
        File.WriteAllText(path, filled.ToString());

        using var package = EditorPackageFile.Open(Package("2", ("Assets/Kit/Tile.png", "png"), ("Assets/Kit/Tile.png.meta", meta.Replace("}", ", \"alwaysInclude\": true }", StringComparison.Ordinal))));
        Assert.DoesNotContain(EditorPackageImporter.Plan(project, package).Files, f => f.KeepsMine);

        filled["settings"]!["pixelsPerUnit"] = 7;
        File.WriteAllText(path, filled.ToString());
        Assert.Equal("Assets/Kit/Tile.png.meta", Assert.Single(EditorPackageImporter.Plan(project, package).Files, f => f.Question is not null).Target);
    }

    [Fact]
    public void AReceiptWithoutSums_AsksAboutEveryFileThatDiffers()
    {
        var project = NewProject();
        Write(project.RootDirectory, "Assets/Kit/same.txt", "new");
        Write(project.RootDirectory, "Assets/Kit/other.txt", "old, or mine");
        Write(project.RootDirectory, "Assets/Kit/gone.txt", "old, or mine");
        Write(project.RootDirectory, "ProjectSettings/Packages/Kit.json",
            """{ "schemaVersion": 1, "name": "Kit", "version": "1", "files": [ "Assets/Kit/gone.txt", "Assets/Kit/other.txt", "Assets/Kit/same.txt" ] }""");

        using var package = EditorPackageFile.Open(Package("2", ("Assets/Kit/same.txt", "new"), ("Assets/Kit/other.txt", "new")));
        var plan = EditorPackageImporter.Plan(project, package);
        Assert.Equal("Assets/Kit/other.txt", Assert.Single(plan.Files, f => f.Question is not null).Target);
        Assert.Equal(["Assets/Kit/gone.txt"], plan.Kept);
        Assert.Empty(plan.Removed);

        string[] all = ["Assets/Kit/other.txt", "Assets/Kit/gone.txt"];
        EditorPackageImporter.Import(project, package, _root, all);
        Assert.Equal("new", Of(project, "Assets/Kit/other.txt"));
        Assert.False(File.Exists(Path.Combine(project.RootDirectory, "Assets/Kit/gone.txt")));
        Assert.Equal("Assets/Kit/other.txt", JObject.Parse(Of(project, "ProjectSettings/Packages/Kit.json"))["files"]![0]!.Value<string>()); // as an older engine reads it
    }

    private static Dictionary<string, string> Everything(GameProject project) =>
        Directory.GetFileSystemEntries(project.RootDirectory, "*", SearchOption.AllDirectories)
            .Select(f => (Name: Path.GetRelativePath(project.RootDirectory, f).Replace('\\', '/'), Full: f)).Where(f => !f.Name.StartsWith("Library", StringComparison.Ordinal))
            .ToDictionary(f => f.Name, f => File.Exists(f.Full) ? File.ReadAllText(f.Full) : "(folder)");

    [Fact]
    public void AnImportThatFailsHalfWay_LeavesTheProjectAsItWas()
    {
        var project = NewProject();
        Install(project, "1", ("Assets/Kit/a.txt", "one"), ("Assets/Kit/gone.txt", "one"), ("Scripts/Kit/K.cs", "class K {}"));
        Directory.CreateDirectory(Path.Combine(project.RootDirectory, "Scripts", "Kit", "Late.cs")); // a file cannot be written over a folder
        var before = Everything(project);

        using var package = EditorPackageFile.Open(Package("2", ("Assets/Kit/a.txt", "two"), ("Assets/Kit/new/b.txt", "two"), ("Editor/Kit/W.cs", "class W {}"), ("Scripts/Kit/K.cs", "class K2 {}"), ("Scripts/Kit/Late.cs", "class Late {}")));
        Assert.ThrowsAny<Exception>(() => EditorPackageImporter.Import(project, package, _root));

        Assert.Equal(before, Everything(project));
        Assert.Null(project.Scripts!.EditorProject);
    }

    [Fact]
    public void AnImportCutShort_IsTakenBackAtTheNextStart_ButNotWhatChangedSince()
    {
        var project = NewProject();
        Install(project, "1", ("Assets/Kit/a.txt", "one"), ("Assets/Kit/b.txt", "one"), ("Assets/Kit/gone.txt", "one"));
        var before = Everything(project);

        // The power went out before the receipt: a, b and c are written, gone.txt not yet removed.
        const string folder = "Library/Recovery/Packages/Kit-before-2/";
        var two = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("two"u8));
        Write(project.RootDirectory, folder + "Assets/Kit/a.txt", "one");
        Write(project.RootDirectory, folder + "Assets/Kit/b.txt", "one");
        Write(project.RootDirectory, folder + "Assets/Kit/gone.txt", "one");
        Write(project.RootDirectory, folder + "import.json", $$"""{ "package": "Kit", "files": { "Assets/Kit/a.txt": "{{two}}", "Assets/Kit/b.txt": "{{two}}", "Assets/Kit/c.txt": "{{two}}", "Assets/Kit/gone.txt": null } }""");
        Write(project.RootDirectory, "Assets/Kit/a.txt", "two");
        Write(project.RootDirectory, "Assets/Kit/c.txt", "two");
        Write(project.RootDirectory, "Assets/Kit/b.txt", "mine since");
        Assert.Equal(["Kit"], EditorPackageImporter.TakeBackUnfinished(project));
        before["Assets/Kit/b.txt"] = "mine since";
        Assert.Equal(before, Everything(project));
        Assert.Empty(EditorPackageImporter.TakeBackUnfinished(project));
    }

    [Fact]
    public void Import_IsRefused_WhenAGuidBelongsToAnotherAsset()
    {
        var project = NewProject();
        Write(project.RootDirectory, "Assets/Mine.png", "png");
        Write(project.RootDirectory, "Assets/Mine.png.meta", $$"""{ "schemaVersion": 1, "guid": "{{AssetGuid}}" }""");
        using var package = EditorPackageFile.Open(WritePackage("Kit", "1.0"));

        var plan = EditorPackageImporter.Plan(project, package);
        Assert.False(plan.CanImport);
        Assert.Contains(plan.Problems, p => p.Contains("Assets/Mine.png.meta", StringComparison.Ordinal));
        Assert.Throws<EditorPackageException>(() => EditorPackageImporter.Import(project, package, _root));
        Assert.False(Directory.Exists(Path.Combine(project.RootDirectory, "Assets", "Kit"))); // nothing changed
    }

    [Fact]
    public void Import_IntoAProjectWithoutScripts_CreatesItsScriptsProject()
    {
        var project = NewProject();
        Directory.Delete(Path.Combine(project.RootDirectory, "Scripts"), recursive: true);
        File.WriteAllText(project.ProjectFile, """{ "schemaVersion": 2, "name": "T", "profile": "2d", "startupScene": "Main.brls" }""");
        project = GameProject.Load(project.ProjectFile);
        using var package = EditorPackageFile.Open(WritePackage("Kit", "1.0"));

        var plan = EditorPackageImporter.Import(project, package, _root);

        Assert.True(plan.CreatesScriptsProject);
        var reloaded = GameProject.Load(project.ProjectFile);
        Assert.Equal("Scripts/Game.Scripts.csproj", reloaded.Scripts!.Project);
        Assert.Equal("Editor/Game.Editor.csproj", reloaded.Scripts.EditorProject);
        Assert.Contains("src/Sdk/GameplayReferences.props", File.ReadAllText(Path.Combine(project.RootDirectory, "Scripts", "Game.Scripts.csproj")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(project.RootDirectory, "Scripts", "Kit", "KitComponent.cs")));
    }

    private GameProject NewProject()
    {
        var directory = Path.Combine(_root, "Game" + Guid.NewGuid().ToString("N")[..6]);
        Write(directory, "Game.brlsproj", """{ "schemaVersion": 2, "name": "T", "profile": "2d", "startupScene": "Main.brls", "scripts": { "project": "Scripts/Game.Scripts.csproj" } }""");
        Write(directory, "Assets/Main.brls", "{}"); // a project needs its startup scene to load
        Write(directory, "Scripts/Game.Scripts.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        return GameProject.Load(Path.Combine(directory, "Game.brlsproj"));
    }

    private string WritePackage(string name, string version, bool extraScript = false)
    {
        var source = Path.Combine(_root, $"src-{name}-{version}");
        Write(source, $"Assets/{name}/Tile.png", "png");
        Write(source, $"Assets/{name}/Tile.png.meta", $$"""{ "schemaVersion": 1, "guid": "{{AssetGuid}}" }""");
        Write(source, $"Scripts/{name}/KitComponent.cs", "class KitComponent {}");
        Write(source, $"Editor/{name}/KitWindow.cs", "class KitWindow {}");
        Write(source, $"Scripts/{name}/obj/Ignored.cs", "skipped");
        if (extraScript)
        {
            Write(source, $"Scripts/{name}/Old.cs", "class Old {}");
        }

        return EditorPackageFile.Write(source, new EditorPackageManifest(name, version, "A kit"), Path.Combine(_root, $"{name}-{version}.brlsbundle"));
    }

    private static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
