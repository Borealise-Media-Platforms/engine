// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Tests;

public sealed class AndroidRunnerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-run-").FullName;
    private readonly List<string> _said = [];
    private string _devices = "PHONE1 device model:Pixel_6a\n";
    private string? _refuses;
    private volatile bool _runs;
    private bool _removed;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task TheGameRunsOnThePhone_UntilItEndsThere()
    {
        using var phone = Runner();
        phone.Start();
        await phone.Working;
        Assert.Equal(PublishStep.Done, phone.State.Step);
        Assert.Equal("Pixel 6a", phone.RunsOn?.Model);
        Assert.Equal("Pixel 6a", Runner().LastName); // the next start of the editor offers it

        await phone.StopGameAsync();
        Assert.False(_runs);
        Assert.Null(phone.RunsOn);
    }

    [Fact]
    public async Task WithoutAPhone_NothingIsBuilt()
    {
        _devices = "";
        using var phone = Runner();
        phone.Start();
        await phone.Working;
        Assert.Equal(PublishStep.Failed, phone.State.Step);
        Assert.Contains("No phone is connected", phone.State.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("build", _said);

        await phone.Look();
        Assert.Contains("USB debugging", phone.Note, StringComparison.Ordinal);
        _devices = "PHONE1 device model:Pixel_6a\n";
        await phone.Look();
        Assert.Null(phone.Note);
    }

    [Fact]
    public async Task AGameFromAnotherComputer_IsRemovedOnlyAfterAYes()
    {
        _refuses = "Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE]";
        using var phone = Runner();
        phone.Start();
        await phone.Working;
        Assert.True(phone.MayRemove);
        Assert.False(_removed);

        phone.RemoveAndRun();
        await phone.Working;
        Assert.True(_removed);
        Assert.False(phone.MayRemove);
        Assert.Equal(PublishStep.Done, phone.State.Step);
    }

    private AndroidRunner Runner()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        Directory.CreateDirectory(Path.Combine(_root, "Out", "Game_Data"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 2, "name": "Game", "profile": "2d", "startupScene": "Main.brls" }""");
        File.WriteAllText(Path.Combine(_root, "Out", "Game_Data", "package.json"), "{}");
        File.WriteAllText(Path.Combine(_root, "Out", AndroidTrial.StampFile), "1");
        var apk = Path.Combine(_root, "Out", "Game.apk");
        File.WriteAllText(apk, "apk");
        return new AndroidRunner(GameProject.Load(_root), _ => { }, _said.Add, (level, text) => _said.Add($"{level} {text}"), () => new AndroidRunWork(
            _ => Task.FromResult<IReadOnlyList<string>>([]), (_, _) => Task.FromResult<string?>(null),
            new AndroidDebugBridge((arguments, _) => Task.FromResult(Adb(string.Join(' ', arguments)))),
            _ => (_, _) =>
            {
                _said.Add("build");
                return Task.FromResult(new BuildResult(true, null, Path.GetDirectoryName(apk), apk, [], TimeSpan.Zero));
            },
            _ => null));
    }

    private DotnetResult Adb(string asked)
    {
        DotnetResult Good(string output) => new(0, output, TimeSpan.Zero);
        bool Has(string part) => asked.Contains(part, StringComparison.Ordinal);
        if (Has("am start"))
        {
            _runs = true;
        }
        else if (Has("force-stop"))
        {
            _runs = false;
        }
        else if (Has("uninstall"))
        {
            (_removed, _refuses) = (true, null);
        }

        return Has("devices") ? Good(_devices)
            : Has("getprop") ? Good("15\n35\narm64-v8a\nGoogle\n")
            : Has(" install ") && _refuses is { } refuses ? new DotnetResult(1, refuses, TimeSpan.Zero)
            : Has("resolve-activity") ? Good("com.brlsengine.game.trial/x.GameActivity")
            : Has("pidof") ? Good(_runs ? "1" : "none")
            : Has("cat 'files/trial/sent.txt'") ? new DotnetResult(1, "", TimeSpan.Zero)
            : Good("");
    }
}
