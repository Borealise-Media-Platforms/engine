// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Modules;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Runtime.Tests;

public sealed class ProjectProfileMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "brls-profile-" + Guid.NewGuid().ToString("N"));

    public ProjectProfileMigrationTests() => Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string ProjectFile => Path.Combine(_root, "Game.brlsproj");

    private void WriteProject(string profileProperty, int schemaVersion = 2) =>
        File.WriteAllText(ProjectFile, $$"""{ "schemaVersion": {{schemaVersion}}, "name": "Game", {{profileProperty}} "startupScene": "Scenes/Main.brls", "window": { "width": 640, "height": 360 } }""");

    private void WriteScene(string file, params string[] components) =>
        File.WriteAllText(Path.Combine(_root, "Assets", file),
            "{ \"schemaVersion\": 3, \"name\": \"S\", \"gameObjects\": [ { \"id\": \"" + Guid.NewGuid() + "\", \"name\": \"O\", \"components\": ["
            + string.Join(", ", components.Select(c => $"{{ \"type\": \"{c}\", \"data\": {{}} }}")) + "] } ] }");

    [Theory]
    [InlineData("\"profile\": \"2d\",", ProjectProfile.TwoD)]
    [InlineData("\"profile\": \"3D\",", ProjectProfile.ThreeD)]
    public void CurrentProjects_DeclareTheirProfile(string property, ProjectProfile expected)
    {
        WriteScene("Scenes/Main.brls");
        WriteProject(property);
        var project = GameProject.Load(_root);
        Assert.Equal(expected, project.Profile);
        Assert.False(project.NeedsProfileMigration);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"profile\": \"hybrid\",")]
    [InlineData("\"profile\": 2,")]
    public void CurrentProjects_WithoutAValidProfile_DoNotLoad(string property)
    {
        WriteScene("Scenes/Main.brls");
        WriteProject(property);
        var ex = Assert.Throws<SerializationException>(() => GameProject.Load(_root));
        Assert.Contains("profile", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LegacyProject_Loads_AndIsMigratedToItsInferredProfile_WithABackup()
    {
        WriteScene("Scenes/Main.brls", "Borealise.Engine.Camera", "Borealise.Engine.MeshRenderer");
        WriteProject("", schemaVersion: 1);
        var original = File.ReadAllText(ProjectFile);
        var project = GameProject.Load(_root);
        Assert.True(project.NeedsProfileMigration);

        // Resolving (build, run) infers without touching the file.
        var resolved = ProjectProfileMigration.Resolve(project);
        Assert.Equal((ProjectProfile.ThreeD, true), (resolved.Profile, resolved.IsInferred));
        Assert.Equal(original, File.ReadAllText(ProjectFile));

        var migrated = ProjectProfileMigration.Migrate(project);
        Assert.Equal(ProjectProfile.ThreeD, migrated.Profile);
        Assert.Equal(original, File.ReadAllText(ProjectFile + ".v1.bak"));
        var saved = JObject.Parse(File.ReadAllText(ProjectFile));
        Assert.Equal(("3d", 2, 640), (saved.Value<string>("profile"), saved.Value<int>("schemaVersion"), saved["window"]!.Value<int>("width")));
        Assert.False(File.Exists(ProjectFile + ".tmp"));

        var reloaded = GameProject.Load(_root);
        Assert.Equal(ProjectProfile.ThreeD, reloaded.Profile);
        Assert.Null(ProjectProfileMigration.Migrate(reloaded).Inference); // already migrated: nothing to do
        Assert.Equal(original, File.ReadAllText(ProjectFile + ".v1.bak")); // the backup is never overwritten
    }

    [Fact]
    public void LegacyProject_WithMixedContent_NeedsAnExplicitChoice()
    {
        WriteScene("Scenes/Main.brls", "Borealise.Engine.SpriteRenderer");
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Prefabs"));
        WriteScene("Prefabs/Crate.brlsprefab", "Borealise.Engine.Rigidbody");
        WriteProject("", schemaVersion: 1);
        var original = File.ReadAllText(ProjectFile);
        var project = GameProject.Load(_root);

        var conflict = Assert.Throws<ProfileConflictException>(() => ProjectProfileMigration.Resolve(project));
        Assert.Contains("Prefabs/Crate.brlsprefab", conflict.Message, StringComparison.Ordinal);
        Assert.Throws<ProfileConflictException>(() => ProjectProfileMigration.Migrate(project));
        Assert.Throws<InvalidOperationException>(() => ProjectProfileMigration.Migrate(project, ProjectProfile.App)); // it has a world, even two
        Assert.Equal(original, File.ReadAllText(ProjectFile)); // nothing written without a decision

        Assert.Equal(ProjectProfile.TwoD, ProjectProfileMigration.Migrate(project, ProjectProfile.TwoD).Profile);
        Assert.Equal(ProjectProfile.TwoD, GameProject.Load(_root).Profile);
    }

    [Fact]
    public void AChoiceThatContradictsTheContent_IsRejected()
    {
        WriteScene("Scenes/Main.brls", "Borealise.Engine.Tilemap");
        WriteProject("", schemaVersion: 1);
        var project = GameProject.Load(_root);
        Assert.Throws<InvalidOperationException>(() => ProjectProfileMigration.Migrate(project, ProjectProfile.ThreeD));
        Assert.True(GameProject.Load(_root).NeedsProfileMigration);

        // A project without profile-specific content can be either.
        WriteScene("Scenes/Main.brls", "Borealise.Engine.Camera");
        Assert.Equal(ProjectProfile.ThreeD, ProjectProfileMigration.Migrate(GameProject.Load(_root), ProjectProfile.ThreeD).Profile);
        Assert.Throws<InvalidOperationException>(() => ProjectProfileMigration.Migrate(GameProject.Load(_root), ProjectProfile.TwoD));
    }

    [Fact]
    public void BrokenScenes_AreSkippedAndListed()
    {
        WriteScene("Scenes/Main.brls", "Borealise.Engine.MeshRenderer");
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Broken.brls"), "{ not json");
        WriteProject("", schemaVersion: 1);
        var unreadable = new List<string>();
        Assert.Equal(ProjectProfile.ThreeD, ProjectProfileMigration.Infer(GameProject.Load(_root), unreadable).Profile);
        Assert.Equal(["Scenes/Broken.brls"], unreadable);
    }
}
