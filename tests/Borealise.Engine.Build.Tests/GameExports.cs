// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

[assembly: AssemblyFixture(typeof(Borealise.Engine.Build.Tests.TestBuildState))]

namespace Borealise.Engine.Build.Tests;

/// <summary>Build numbers of the test builds come from a temporary build state, never the engine tree's (BRLS_BUILD_STATE_DIR).</summary>
public sealed class TestBuildState : IDisposable
{
    public TestBuildState() => Environment.SetEnvironmentVariable("BRLS_BUILD_STATE_DIR", Directory);

    public string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("brls-build-state-").FullName;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("BRLS_BUILD_STATE_DIR", null);
        System.IO.Directory.Delete(Directory, recursive: true);
    }
}

/// <summary>
/// Test classes that publish a real game host (dotnet publish of GameHost). They share the engine's build outputs, so
/// two publishes at once can collide on locked files: these classes run one after another. Builds sign with a
/// development key of their own (<see cref="ExportSigningKeys"/>), not the user's.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GameExports : ICollectionFixture<ExportSigningKeys>
{
    public const string Name = "Game exports";
}

/// <summary>Points the development signing key (SigningKeys.DevelopmentKeyDirectory) at a temporary folder for the export tests.</summary>
public sealed class ExportSigningKeys : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("brls-keys-").FullName;

    public ExportSigningKeys() => Environment.SetEnvironmentVariable("BRLS_KEYS_DIRECTORY", _directory);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("BRLS_KEYS_DIRECTORY", null);
        Directory.Delete(_directory, recursive: true);
    }
}
