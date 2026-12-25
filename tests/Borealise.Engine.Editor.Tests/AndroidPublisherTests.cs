// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Tests;

public sealed class AndroidPublisherTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-apk-").FullName;
    private readonly List<string> _did = [];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private AndroidPublisher Publisher(string[] missing, string? install = null)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 2, "name": "Game", "profile": "2d", "startupScene": "Main.brls" }""");
        var apk = Path.Combine(_root, "Game.apk");
        return new AndroidPublisher(GameProject.Load(_root), _ => { }, _did.Add, () => new AndroidPublishWork(
            _ => Task.FromResult<IReadOnlyList<string>>(missing),
            (_, _) =>
            {
                _did.Add("install");
                return Task.FromResult(install);
            },
            _ =>
            {
                _did.Add("build");
                File.WriteAllText(apk, "apk");
                return Task.FromResult(new BuildResult(true, null, _root, apk, [], TimeSpan.Zero));
            }));
    }

    [Fact]
    public async Task WithTheTools_ItBuildsTheApk()
    {
        using var android = Publisher([]);
        android.Start();
        await android.Working;
        Assert.Equal(PublishStep.Done, android.State.Step);
        Assert.Equal(["build", android.File], _did);
        Assert.EndsWith("Game.apk", android.File, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutThem_ItAsksAndNamesTheLicences_ThenInstallsAndBuilds()
    {
        using var android = Publisher(["a Java Development Kit"]);
        android.Start();
        await android.Working;
        Assert.Equal(PublishStep.NeedsTools, android.State.Step);
        Assert.Contains(AndroidTools.Licenses, android.State.Text, StringComparison.Ordinal);
        Assert.Empty(_did); // nothing before the user's yes

        android.InstallAndGoOn();
        await android.Working;
        Assert.Equal(PublishStep.Done, android.State.Step);
        Assert.Equal(["install", "build", android.File], _did);
    }

    [Fact]
    public async Task AFailedInstall_GivesTheCommand()
    {
        using var android = Publisher([], install: "no network");
        android.InstallAndGoOn();
        await android.Working;
        Assert.Equal((PublishStep.Failed, "brls tools android --accept-licenses"), (android.State.Step, android.State.Command));
        Assert.Equal(["install"], _did);
    }
}
