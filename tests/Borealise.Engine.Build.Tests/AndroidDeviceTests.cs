// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Buffers.Binary;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

/// <summary>Answers as adb and a phone would: keeps the files sent to it, and fails the way it is told to.</summary>
internal sealed class FakePhone
{
    private string? _pushed;

    public List<string> Asked { get; } = [];

    public Dictionary<string, string> Files { get; } = [];

    public bool Installed { get; set; }

    public bool Runs { get; set; }

    public string? InstallSays { get; set; }

    public string? FailsOn { get; set; }

    public AndroidDebugBridge Adb => new((arguments, _) => Task.FromResult(Answer([.. arguments])));

    public static AndroidDevice Device { get; } = new("PHONE1", "device", "Pixel 6a", "15", 35, "android-arm64");

    private static DotnetResult Good(string output = "") => new(0, output, TimeSpan.Zero);

    private static DotnetResult Bad(string output) => new(1, output, TimeSpan.Zero);

    private DotnetResult Answer(string[] a)
    {
        var all = string.Join(' ', a);
        Asked.Add(all);
        if (FailsOn is { } part && all.Contains(part, StringComparison.Ordinal))
        {
            return Bad("adb: device 'PHONE1' not found");
        }

        if (a[0] == "devices")
        {
            return Good("* daemon started successfully\nList of devices attached\nPHONE1  device usb:1-4 product:bluejay model:Pixel_6a transport_id:1\nEMU  unauthorized usb:1-5\n");
        }

        if (a[2] == "install")
        {
            if (InstallSays is { } says)
            {
                return Bad(says);
            }

            Installed = true;
            return Good("Success");
        }

        if (a[2] == "push")
        {
            _pushed = File.ReadAllText(a[3]);
            return Good();
        }

        var shell = a[3];
        return shell switch
        {
            _ when shell.StartsWith("getprop", StringComparison.Ordinal) => Good("15\n35\narm64-v8a,armeabi-v7a\nGoogle\n"),
            _ when shell.StartsWith("date", StringComparison.Ordinal) => Good("1767000000\n"),
            _ when shell.StartsWith("df", StringComparison.Ordinal) => Good("Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/fuse 1000 900 10240 90% /data\n"),
            _ when shell.StartsWith("dumpsys", StringComparison.Ordinal) => Good("    versionCode=9 minSdk=26\n    versionName=2.0.1\n"),
            _ when shell.StartsWith("cmd package", StringComparison.Ordinal) => Good($"priority=0\n{shell.Split(' ')[^1]}/crc64.GameActivity\n"),
            _ when shell.StartsWith("am start", StringComparison.Ordinal) => Start(),
            _ when shell.StartsWith("am force-stop", StringComparison.Ordinal) => Stop(),
            _ when shell.StartsWith("pm uninstall", StringComparison.Ordinal) => Remove(),
            _ when shell.StartsWith("pidof", StringComparison.Ordinal) => Good(Runs ? "4242\n" : "none\n"),
            _ when !Installed && shell.Contains("run-as", StringComparison.Ordinal) => Bad("run-as: unknown package"),
            _ when shell.Contains(" cat '", StringComparison.Ordinal) && !shell.StartsWith("cat", StringComparison.Ordinal) => Files.TryGetValue(shell.Split('\'')[1], out var text) ? Good(text) : Bad("cat: no such file"),
            _ when shell.StartsWith("cat ", StringComparison.Ordinal) => Write(shell),
            _ when shell.Contains("rm -f files", StringComparison.Ordinal) || shell.Contains("rm -f '", StringComparison.Ordinal) => Delete(shell),
            _ => Good(),
        };
    }

    private DotnetResult Start()
    {
        Runs = true;
        return Good("Starting: Intent");
    }

    private DotnetResult Stop()
    {
        Runs = false;
        return Good();
    }

    private DotnetResult Remove()
    {
        (Installed, InstallSays) = (false, null);
        Files.Clear();
        return Good("Success");
    }

    private DotnetResult Write(string shell)
    {
        Files[Plain(shell)[(Plain(shell).LastIndexOf('>') + 1)..].Trim()] = _pushed!;
        return Good();
    }

    private DotnetResult Delete(string shell)
    {
        foreach (var file in Plain(shell).Split(' ').Where(f => f.StartsWith("files/", StringComparison.Ordinal)))
        {
            Files.Remove(file);
        }

        return Good();
    }

    private static string Plain(string shell) => shell.Replace("'\\''", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal);
}

public sealed class AndroidDeviceTests : IDisposable
{
    private static readonly string[] AppAndPackages = ["install", "game.brlspack", "package.json"];
    private readonly string _root = Directory.CreateTempSubdirectory("brls-phone-").FullName;
    private readonly FakePhone _phone = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task ThePhonesAreListed_WithWhatTheirOwnersCallThem()
    {
        var devices = await _phone.Adb.ListAsync(Token);

        Assert.Equal(FakePhone.Device, devices[0]);
        Assert.Equal("Pixel 6a, Android 15", devices[0].ToString());
        Assert.Equal("unauthorized", devices[1].State);
        Assert.Same(devices[0], AndroidDebugBridge.Choose(devices, "one that is gone"));
    }

    [Theory]
    [InlineData("", AndroidTrouble.NoDevice, "Build number")]
    [InlineData("A unauthorized usb:1", AndroidTrouble.Unauthorized, "Unlock the phone")]
    [InlineData("A offline", AndroidTrouble.Offline, "does not answer")]
    [InlineData("A no permissions (user in plugdev group; are your udev rules wrong?)", AndroidTrouble.Offline, "udev")]
    public void WithoutAPhoneToUse_ItIsSaidWhatToDo(string line, AndroidTrouble trouble, string says)
    {
        var problem = Assert.Throws<AndroidDeviceException>(() => AndroidDebugBridge.Choose(AndroidDebugBridge.ParseDevices("List of devices attached\n" + line), null));
        Assert.Equal(trouble, problem.Trouble);
        Assert.Contains(says, problem.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures do not match", AndroidTrouble.OtherKey, "saves")]
    [InlineData("INSTALL_FAILED_VERSION_DOWNGRADE", AndroidTrouble.Newer, "2.0.1")]
    [InlineData("INSTALL_FAILED_INSUFFICIENT_STORAGE", AndroidTrouble.NoRoom, "10.0 MB free")]
    [InlineData("INSTALL_FAILED_USER_RESTRICTED: Install canceled by user", AndroidTrouble.Refused, "Install via USB")]
    [InlineData("error: device 'PHONE1' not found", AndroidTrouble.Offline, "not connected any more")]
    [InlineData("INSTALL_FAILED_SOMETHING_NEW", AndroidTrouble.Other, "SOMETHING_NEW")]
    public async Task WhatThePhoneRefuses_IsSaidInWords(string says, AndroidTrouble trouble, string words)
    {
        _phone.InstallSays = $"adb: failed to install x.apk: Failure [{says}]";
        var problem = await Assert.ThrowsAsync<AndroidDeviceException>(() => _phone.Adb.InstallAsync(FakePhone.Device, "x.apk", "com.a.b", Token));
        Assert.Equal(trouble, problem.Trouble);
        Assert.Contains(words, problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAddressOverWiFi_IsNoOptionForAdb()
    {
        await Assert.ThrowsAsync<AndroidDeviceException>(() => _phone.Adb.ConnectAsync("-H evil:1", Token));
        Assert.Empty(_phone.Asked);
    }

    [Fact]
    public async Task OnlyWhatChangedIsSent()
    {
        var run = Trial("app1", ("package.json", "1"), ("game.brlspack", "code"));
        await run.RunAsync(FakePhone.Device, false, _ => { }, Token);
        Assert.Equal(AppAndPackages, Sent());
        Assert.True(_phone.Runs);

        _phone.Asked.Clear();
        await run.RunAsync(FakePhone.Device, false, _ => { }, Token);
        Assert.Empty(Sent());

        _phone.Asked.Clear();
        await Trial("app1", ("package.json", "2"), ("game.brlspack", "code")).RunAsync(FakePhone.Device, false, _ => { }, Token);
        Assert.Equal(["package.json"], Sent());
        Assert.Equal("2", _phone.Files["files/trial/Game_Data/package.json"]);

        _phone.Asked.Clear();
        await Trial("app2", ("package.json", "2")).RunAsync(FakePhone.Device, false, _ => { }, Token); // another engine or icon: another app
        Assert.Equal(["install"], Sent());
        Assert.DoesNotContain("files/trial/Game_Data/game.brlspack", _phone.Files.Keys); // what the game no longer has goes
    }

    [Fact]
    public async Task ACablePulledWhileSending_MeansSendingAgain()
    {
        await Trial("app", ("package.json", "1"), ("game.brlspack", "a")).RunAsync(FakePhone.Device, false, _ => { }, Token);
        var run = Trial("app", ("package.json", "2"), ("game.brlspack", "b"));
        _phone.FailsOn = "package.json /data/"; // the path before it has the slashes of this computer
        var problem = await Assert.ThrowsAsync<AndroidDeviceException>(() => run.RunAsync(FakePhone.Device, false, _ => { }, Token));
        Assert.Equal(AndroidTrouble.Offline, problem.Trouble);
        Assert.DoesNotContain(AndroidTrial.SentFile, _phone.Files.Keys);

        _phone.FailsOn = null;
        await run.RunAsync(FakePhone.Device, false, _ => { }, Token);
        Assert.Equal("2", _phone.Files["files/trial/Game_Data/package.json"]);
        Assert.Equal("b", _phone.Files["files/trial/Game_Data/game.brlspack"]);
    }

    [Fact]
    public async Task TheAppOfAnotherComputer_IsRemovedOnlyWhenAsked()
    {
        var run = Trial("app", ("package.json", "1"));
        _phone.InstallSays = "Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE]";
        await Assert.ThrowsAsync<AndroidDeviceException>(() => run.RunAsync(FakePhone.Device, false, _ => { }, Token));
        Assert.DoesNotContain(_phone.Asked, a => a.Contains("uninstall", StringComparison.Ordinal));

        await run.RunAsync(FakePhone.Device, true, _ => { }, Token);
        Assert.True(_phone.Runs);
    }

    [Fact]
    public async Task TheLogEnds_WithTheGameOrThePhone()
    {
        _phone.Runs = true;
        using var log = new AndroidLog(_phone.Adb, FakePhone.Device, "com.a.b", "1", (_, _) => { }, _ => null, TimeSpan.FromMilliseconds(5));
        _phone.Runs = false;
        Assert.Equal("The game ended on Pixel 6a.", await log.Ended.WaitAsync(TimeSpan.FromSeconds(10), Token));

        _phone.FailsOn = "pidof";
        using var lost = new AndroidLog(_phone.Adb, FakePhone.Device, "com.a.b", "1", (_, _) => { }, _ => null, TimeSpan.FromMilliseconds(5));
        Assert.Contains("goes on there", await lost.Ended.WaitAsync(TimeSpan.FromSeconds(10), Token), StringComparison.Ordinal);
    }

    [Fact]
    public void ALineOfTheLog_IsItsLevelAndText()
    {
        Assert.Equal(('W', "12:00 WRN: low"), AndroidDebugBridge.ParseLog("W/Borealise.Engine: 12:00 WRN: low"));
        Assert.Equal(('E', "FATAL EXCEPTION: main"), AndroidDebugBridge.ParseLog("E/AndroidRuntime: FATAL EXCEPTION: main"));
        Assert.Null(AndroidDebugBridge.ParseLog("--------- beginning of main"));
    }

    [Fact]
    public void AVersionThatFalls_IsNoticedBeforeAStoreDoes()
    {
        Assert.Empty(AndroidExport.CheckVersion(new Version(0, 1, 5), true, 100_004));
        Assert.Empty(AndroidExport.CheckVersion(null, false, null));
        Assert.Empty(AndroidExport.CheckVersion(new Version(0, 1, 5), false, 100_005)); // the same one again, on a phone
        Assert.Equal("BRLB137", Assert.Single(AndroidExport.CheckVersion(null, true, null)).Code);
        var same = Assert.Single(AndroidExport.CheckVersion(new Version(0, 1, 5), true, 100_005));
        Assert.Equal("BRLB138", same.Code);
        Assert.Contains("0.1.6 or higher", same.Message, StringComparison.Ordinal);
        Assert.Equal("BRLB138", Assert.Single(AndroidExport.CheckVersion(new Version(0, 1, 4), false, 100_005)).Code);
    }

    [Fact]
    public void AKeyRemembersTheHighestVersionBuiltWithIt()
    {
        var key = new AndroidKey(_root);
        key.Built(5);
        Assert.Null(key.LastVersion); // no key: a test
        File.WriteAllText(key.Keystore, "");
        File.WriteAllText(key.Password, "");
        key.Built(5);
        key.Built(3);
        Assert.Equal(5, key.LastVersion);
    }

    [Theory]
    [InlineData(16384, true)]
    [InlineData(65536, true)]
    [InlineData(4096, false)]
    public void ALibraryForSmallPages_IsFound(int alignment, bool good)
    {
        var library = new byte[128];
        "\u007fELF"u8.CopyTo(library);
        (library[4], library[5]) = (2, 1);
        BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(32), 64);
        BinaryPrimitives.WriteUInt16LittleEndian(library.AsSpan(54), 56);
        BinaryPrimitives.WriteUInt16LittleEndian(library.AsSpan(56), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(library.AsSpan(64), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(library.AsSpan(112), (ulong)alignment);
        Assert.Equal(good, AndroidExport.HasLargePages(library));
    }

    [Fact]
    public void TheEnginesOwnLibraries_LoadOnNewPhones()
    {
        var native = Path.Combine(EngineLocation.FindRoot(), "src", "Engine", "Borealise.Engine.GameHost.Android", "Native");
        Assert.All(Directory.EnumerateFiles(native, "*.so", SearchOption.AllDirectories), f => Assert.True(AndroidExport.HasLargePages(File.ReadAllBytes(f)), f));
    }

    [Fact]
    public void AGameThatIsGivenAway_HasNoneOfTheTrial()
    {
        var host = Path.Combine(EngineLocation.FindRoot(), "src", "Engine", "Borealise.Engine.GameHost.Android");
        var project = File.ReadAllLines(Path.Combine(host, "Borealise.Engine.GameHost.Android.csproj"));
        Assert.All(project.Where(l => l.Contains("BRLS_TRIAL", StringComparison.Ordinal) || l.Contains("brlsTrial=true", StringComparison.Ordinal)),
            l => Assert.Contains("'$(BrlsTrialRuntime)' != ''", l, StringComparison.Ordinal));
        var before = File.ReadAllText(Path.Combine(host, "GameData.cs")).Split("\"trial\"")[0];
        Assert.True(before.LastIndexOf("#if BRLS_TRIAL", StringComparison.Ordinal) > before.LastIndexOf("#e", StringComparison.Ordinal));
    }

    private List<string> Sent() =>
        [.. _phone.Asked.Where(a => a.Contains(" install ", StringComparison.Ordinal)).Select(_ => "install"),
         .. _phone.Asked.Where(a => a.Contains(" push ", StringComparison.Ordinal) && a.Contains("Game_Data", StringComparison.Ordinal)).Select(a => Path.GetFileName(a.Split(' ')[3])).Order(StringComparer.Ordinal)];

    private AndroidTrialRun Trial(string stamp, params (string Name, string Text)[] files)
    {
        var data = Path.Combine(_root, "Game_Data");
        if (Directory.Exists(data))
        {
            Directory.Delete(data, recursive: true);
        }

        Directory.CreateDirectory(data);
        foreach (var (name, text) in files)
        {
            File.WriteAllText(Path.Combine(data, name), text);
        }

        var apk = Path.Combine(_root, "Game.apk");
        File.WriteAllText(apk, "apk");
        File.WriteAllText(Path.Combine(_root, AndroidTrial.StampFile), stamp);
        return new AndroidTrialRun(_phone.Adb, new GameProject { Name = "Game" }, (_, _) => Task.FromResult(new BuildResult(true, null, _root, apk, [], TimeSpan.Zero)));
    }
}
