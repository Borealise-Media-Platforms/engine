// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Borealise.Engine.Build;

/// <summary>Why a phone does not take or run a game.</summary>
public enum AndroidTrouble
{
    NoDevice,

    /// <summary>The phone asks its owner whether to trust this computer.</summary>
    Unauthorized,
    Offline,
    TooOld,

    /// <summary>The same app is there, signed on another computer. Only removing it, with its saves, helps.</summary>
    OtherKey,

    /// <summary>A newer version of it is there.</summary>
    Newer,
    NoRoom,

    /// <summary>The phone's maker has a switch of its own for apps that come by cable.</summary>
    Refused,
    Other,
}

/// <summary>Said to whoever holds the phone, with what to do.</summary>
public sealed class AndroidDeviceException(AndroidTrouble trouble, string message) : Exception(message)
{
    public AndroidTrouble Trouble { get; } = trouble;
}

/// <param name="Serial">adb's name for it.</param>
/// <param name="State">"device" when it can be used, else "unauthorized", "offline", ...</param>
/// <param name="Model">What its owner calls it: "Pixel 6a".</param>
/// <param name="Release">Android's version: "15".</param>
/// <param name="Api">Android's number for programs: 35.</param>
/// <param name="Runtime">.NET's name for its processor ("android-arm64"); null when games do not run on it.</param>
public sealed record AndroidDevice(string Serial, string State, string Model, string Release = "", int Api = 0, string? Runtime = null)
{
    public bool IsReady => State == "device";

    public bool IsWireless => Serial.Contains(':', StringComparison.Ordinal) || Serial.Contains("_adb-tls-connect", StringComparison.Ordinal);

    public override string ToString() => IsReady ? $"{Model}, Android {Release}{(IsWireless ? ", Wi-Fi" : "")}" : $"{Model} ({(State == "unauthorized" ? "asks to be allowed" : State)})";
}

/// <summary>Google's <c>adb</c>, which talks to phones: what is connected, and putting a game there to try it.</summary>
/// <param name="run">Runs adb with arguments; tests answer in its place.</param>
public sealed partial class AndroidDebugBridge(Func<IReadOnlyList<string>, CancellationToken, Task<DotnetResult>> run)
{
    /// <summary>The oldest Android the host runs on.</summary>
    public const int OldestApi = 26;

    private static readonly (string Abi, string Runtime)[] Processors = [("arm64-v8a", "android-arm64"), ("x86_64", "android-x64"), ("armeabi-v7a", "android-arm")];

    /// <summary>The one that came with Android's tools.</summary>
    public static AndroidDebugBridge OfTools() =>
        new((arguments, stop) => DotnetCli.RunProcessAsync(AndroidTools.Adb, arguments, Path.GetTempPath(), TimeSpan.FromMinutes(5), stop));

    /// <summary>Phones and emulators, the ones that can be used first.</summary>
    public async Task<IReadOnlyList<AndroidDevice>> ListAsync(CancellationToken cancellationToken)
    {
        var listed = await run(["devices", "-l"], cancellationToken).ConfigureAwait(false);
        if (!listed.Succeeded)
        {
            throw new AndroidDeviceException(AndroidTrouble.Other, $"adb does not answer: {Said(listed)}");
        }

        List<AndroidDevice> devices = [];
        foreach (var device in ParseDevices(listed.Output))
        {
            devices.Add(device.IsReady ? await AskAsync(device, cancellationToken).ConfigureAwait(false) : device);
        }

        return [.. devices.OrderByDescending(d => d.IsReady)];
    }

    /// <summary>Reads <c>adb devices -l</c>: "28221JEGR1 device usb:1-4 product:bluejay model:Pixel_6a ...".</summary>
    public static IReadOnlyList<AndroidDevice> ParseDevices(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return [.. from line in Lines(output)
                   let words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                   where words.Length >= 2 && words[1] is "device" or "unauthorized" or "offline" or "recovery" or "sideload" or "authorizing" or "connecting" or "no"
                   let model = words.FirstOrDefault(w => w.StartsWith("model:", StringComparison.Ordinal))
                   select new AndroidDevice(words[0], words[1] == "no" ? "no permissions" : words[1], model is null ? words[0] : model["model:".Length..].Replace('_', ' '))];
    }

    /// <summary>The phone to use: the wanted one, else the first that can be. Says what to do when there is none.</summary>
    /// <exception cref="AndroidDeviceException">No phone can be used.</exception>
    public static AndroidDevice Choose(IReadOnlyList<AndroidDevice> devices, string? serial)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var device = devices.FirstOrDefault(d => d.Serial == serial) ?? devices.FirstOrDefault(d => d.IsReady) ?? (devices.Count > 0 ? devices[0] : null);
        return device switch
        {
            null => throw new AndroidDeviceException(AndroidTrouble.NoDevice, NoDevice()),
            { State: "unauthorized" or "authorizing" } => throw new AndroidDeviceException(AndroidTrouble.Unauthorized, "Unlock the phone: it asks whether to allow debugging from this computer. Allow it, then try again."),
            { State: "no permissions" } => throw new AndroidDeviceException(AndroidTrouble.Offline, "This computer may not use the phone's cable. On Linux install your system's package with Android's udev rules (android-sdk-platform-tools-common, android-udev), then plug the phone in again."),
            { IsReady: false } => throw new AndroidDeviceException(AndroidTrouble.Offline, $"{device.Model} does not answer. Unlock it, and plug the cable in again."),
            { Api: > 0 and < OldestApi } => throw new AndroidDeviceException(AndroidTrouble.TooOld, $"{device.Model} has Android {device.Release}. Games need Android 8 or later."),
            { Runtime: null } => throw new AndroidDeviceException(AndroidTrouble.TooOld, $"Games do not run on the processor of {device.Model}."),
            _ => device,
        };
    }

    /// <summary>Pairs a phone over Wi-Fi with the address and the code it shows (Android 11 and later).</summary>
    /// <exception cref="AndroidDeviceException">It did not work.</exception>
    public Task PairAsync(string address, string code, CancellationToken cancellationToken) => WirelessAsync(["pair", Address(address), code.Trim()], "Successfully paired", cancellationToken);

    /// <summary>Connects to a paired phone at the address its "Wireless debugging" screen shows, which is not the one it paired at.</summary>
    /// <exception cref="AndroidDeviceException">It did not work.</exception>
    public Task ConnectAsync(string address, CancellationToken cancellationToken) => WirelessAsync(["connect", Address(address)], "connected to", cancellationToken);

    /// <summary>Installs an app, over an older one of the same key.</summary>
    /// <exception cref="AndroidDeviceException">The phone did not take it.</exception>
    public async Task InstallAsync(AndroidDevice device, string apk, string applicationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var result = await run(["-s", device.Serial, "install", "-r", "-d", apk], cancellationToken).ConfigureAwait(false);
        if (result.Succeeded && !result.Output.Contains("Failure [", StringComparison.Ordinal))
        {
            return;
        }

        var said = Said(result);
        bool Has(string word) => said.Contains(word, StringComparison.Ordinal);
        throw Has("UPDATE_INCOMPATIBLE") || Has("SHARED_USER_INCOMPATIBLE") || Has("INSTALL_FAILED_DUPLICATE_PERMISSION")
            ? new AndroidDeviceException(AndroidTrouble.OtherKey, $"{device.Model} has this game already, put there from another computer (it is signed with another key). It has to be removed first, and the saves this trial made there go with it.")
            : Has("VERSION_DOWNGRADE")
            ? new AndroidDeviceException(AndroidTrouble.Newer, $"{device.Model} has a newer version of this game ({await VersionAsync(device, applicationId, cancellationToken).ConfigureAwait(false)}). It has to be removed first, and the saves this trial made there go with it.")
            : Has("INSUFFICIENT_STORAGE") || Has("not enough space") || Has("No space left")
            ? new AndroidDeviceException(AndroidTrouble.NoRoom, await NoRoomAsync(device, new FileInfo(apk) is { Exists: true } file ? file.Length : 0, cancellationToken).ConfigureAwait(false))
            : Has("USER_RESTRICTED") || Has("INSTALL_FAILED_VERIFICATION_FAILURE") || Has("INSTALL_FAILED_ABORTED")
            ? new AndroidDeviceException(AndroidTrouble.Refused, $"{device.Model} did not allow the install. Look at its screen for a question. On phones of Xiaomi, Redmi and POCO turn on \"Install via USB\" in Developer options, on those of Oppo, Realme and Vivo turn off the check of apps installed by USB.")
            : Has("NO_MATCHING_ABIS")
            ? new AndroidDeviceException(AndroidTrouble.TooOld, $"The app was built for another processor than the one of {device.Model}. Try again.")
            : Lost(device, said) ?? new AndroidDeviceException(AndroidTrouble.Other, $"{device.Model} did not take the app: {said}");
    }

    public async Task RemoveAsync(AndroidDevice device, string applicationId, CancellationToken cancellationToken) =>
        _ = await ShellAsync(device, $"pm uninstall {applicationId}", cancellationToken).ConfigureAwait(false);

    /// <summary>Starts the app's screen. Returns the phone's clock just before, for the log.</summary>
    public async Task<string> StartAsync(AndroidDevice device, string applicationId, CancellationToken cancellationToken)
    {
        var clock = Lines(await ShellAsync(device, "date +%s", cancellationToken).ConfigureAwait(false)).LastOrDefault() ?? "";
        var screen = Lines(await ShellAsync(device, $"cmd package resolve-activity --brief -c android.intent.category.LAUNCHER {applicationId}", cancellationToken).ConfigureAwait(false))
            .LastOrDefault(l => l.StartsWith(applicationId + "/", StringComparison.Ordinal))
            ?? throw new AndroidDeviceException(AndroidTrouble.Other, $"The game is not on {device.Model} any more. Try again.");
        var said = await ShellAsync(device, $"am start -n '{screen}'", cancellationToken).ConfigureAwait(false);
        return said.Contains("Error", StringComparison.Ordinal) ? throw new AndroidDeviceException(AndroidTrouble.Other, $"The game did not start on {device.Model}: {said.Trim()}") : clock;
    }

    public async Task StopAsync(AndroidDevice device, string applicationId, CancellationToken cancellationToken) =>
        _ = await ShellAsync(device, $"am force-stop {applicationId}", cancellationToken).ConfigureAwait(false);

    /// <summary>Whether the app runs; null when the phone cannot be asked any more.</summary>
    public async Task<bool?> IsRunningAsync(AndroidDevice device, string applicationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var result = await run(["-s", device.Serial, "shell", $"pidof {applicationId} || echo none"], cancellationToken).ConfigureAwait(false);
        return result.Succeeded && result.Output.Trim() is { Length: > 0 } said ? said != "none" : null;
    }

    /// <summary>A file of the app's own folder; null when it, or an app that can be tried, is not there.</summary>
    public async Task<string?> ReadAsync(AndroidDevice device, string applicationId, string file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var result = await run(["-s", device.Serial, "shell", $"run-as {applicationId} cat {Quoted(file)}"], cancellationToken).ConfigureAwait(false);
        return result.Succeeded && !result.Output.StartsWith("run-as:", StringComparison.Ordinal) && !result.Output.StartsWith("cat:", StringComparison.Ordinal) ? result.Output : null;
    }

    /// <summary>Copies a file into the app's own folder, which only an app made to be tried lets anybody do.</summary>
    public async Task WriteAsync(AndroidDevice device, string applicationId, string from, string file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var passing = $"/data/local/tmp/{applicationId}.sent";
        var pushed = await run(["-s", device.Serial, "push", from, passing], cancellationToken).ConfigureAwait(false);
        if (!pushed.Succeeded)
        {
            var said = Said(pushed);
            throw said.Contains("No space left", StringComparison.Ordinal)
                ? new AndroidDeviceException(AndroidTrouble.NoRoom, await NoRoomAsync(device, new FileInfo(from).Length, cancellationToken).ConfigureAwait(false))
                : Lost(device, said) ?? new AndroidDeviceException(AndroidTrouble.Other, $"The game could not be sent to {device.Model}: {said}");
        }

        // The shell reads and the app writes: neither may look into the other's folder.
        await InAppAsync(device, applicationId, $"mkdir -p \"$(dirname {Quoted(file)})\" && cat > {Quoted(file)}", passing, cancellationToken).ConfigureAwait(false);
        _ = await ShellAsync(device, $"rm -f {passing}", cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteAsync(AndroidDevice device, string applicationId, IEnumerable<string> files, CancellationToken cancellationToken) =>
        InAppAsync(device, applicationId, $"rm -f {string.Join(' ', files.Select(Quoted))}", null, cancellationToken);

    /// <summary>What <c>adb logcat</c> is asked for: the game's own log and what Android and .NET say when it dies, since it was started.</summary>
    /// <param name="since">The phone's clock (<see cref="StartAsync"/>).</param>
    public static IReadOnlyList<string> LogArguments(AndroidDevice device, string since)
    {
        ArgumentNullException.ThrowIfNull(device);
        return ["-s", device.Serial, "logcat", "-v", "tag", .. since is { Length: > 0 } && since.All(char.IsAsciiDigit) ? ["-T", since + ".000"] : Array.Empty<string>(), "Borealise.Engine:V", "AndroidRuntime:E", "DOTNET:E", "*:S"];
    }

    /// <summary>"W/Borealise.Engine: 12:00:01 WRN ..." as its level (V, D, I, W, E, F) and what was said; null for what is no line of the log.</summary>
    public static (char Level, string Text)? ParseLog(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var match = LogLine().Match(line);
        return match.Success ? (match.Groups[1].Value[0], match.Groups[3].Value) : null;
    }

    [GeneratedRegex(@"^([VDIWEFA])/([^:]*?)\s*: ?(.*)$")]
    private static partial Regex LogLine();

    private async Task<AndroidDevice> AskAsync(AndroidDevice device, CancellationToken cancellationToken)
    {
        var said = Lines(await ShellAsync(device, "getprop ro.build.version.release; getprop ro.build.version.sdk; getprop ro.product.cpu.abilist; getprop ro.product.manufacturer", cancellationToken).ConfigureAwait(false)).ToList();
        if (said.Count < 3)
        {
            return device;
        }

        var abis = said[2].Split(',', StringSplitOptions.TrimEntries);
        return device with
        {
            Release = said[0],
            Api = int.TryParse(said[1], NumberStyles.None, CultureInfo.InvariantCulture, out var api) ? api : 0,
            Runtime = Processors.FirstOrDefault(p => abis.Contains(p.Abi)).Runtime,
            Model = said.Count > 3 && !device.Model.StartsWith(said[3], StringComparison.OrdinalIgnoreCase) && said[3] != "Google" && said[3] != "unknown" ? $"{said[3]} {device.Model}" : device.Model,
        };
    }

    private async Task InAppAsync(AndroidDevice device, string applicationId, string command, string? from, CancellationToken cancellationToken)
    {
        // Quoted twice: for the phone's shell and for the one the app's rights give.
        var inner = $"run-as {applicationId} sh -c {Quoted(command)}";
        var result = await run(["-s", device.Serial, "shell", from is null ? inner : $"cat {from} | {inner}"], cancellationToken).ConfigureAwait(false);
        var said = Said(result);
        if (!result.Succeeded || said.Contains("run-as:", StringComparison.Ordinal) || said.Contains("No space left", StringComparison.Ordinal))
        {
            throw said.Contains("No space left", StringComparison.Ordinal)
                ? new AndroidDeviceException(AndroidTrouble.NoRoom, await NoRoomAsync(device, 0, cancellationToken).ConfigureAwait(false))
                : Lost(device, said) ?? new AndroidDeviceException(AndroidTrouble.Other, $"{device.Model} did not let the game's files in: {said}");
        }
    }

    private async Task<string> ShellAsync(AndroidDevice device, string command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var result = await run(["-s", device.Serial, "shell", command], cancellationToken).ConfigureAwait(false);
        return !result.Succeeded && Lost(device, Said(result)) is { } lost ? throw lost : result.Output;
    }

    private async Task WirelessAsync(IReadOnlyList<string> arguments, string good, CancellationToken cancellationToken)
    {
        var result = await run(arguments, cancellationToken).ConfigureAwait(false);
        if (!result.Output.Contains(good, StringComparison.OrdinalIgnoreCase) || result.Output.Contains("failed", StringComparison.OrdinalIgnoreCase))
        {
            throw new AndroidDeviceException(AndroidTrouble.Offline, $"The phone at {arguments[1]} did not answer as it should. The phone and this computer have to be in the same network, and the address and the code change each time the phone shows them. adb says: {Said(result)}");
        }
    }

    private async Task<string> VersionAsync(AndroidDevice device, string applicationId, CancellationToken cancellationToken) =>
        Lines(await ShellAsync(device, $"dumpsys package {applicationId}", cancellationToken).ConfigureAwait(false)).FirstOrDefault(l => l.StartsWith("versionName=", StringComparison.Ordinal))?["versionName=".Length..] ?? "unknown";

    private async Task<string> NoRoomAsync(AndroidDevice device, long needed, CancellationToken cancellationToken)
    {
        // "Filesystem 1K-blocks Used Available Use% Mounted on"
        var row = Lines(await ShellAsync(device, "df -k /data", cancellationToken).ConfigureAwait(false)).LastOrDefault()?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var free = row.Length >= 4 && long.TryParse(row[3], NumberStyles.None, CultureInfo.InvariantCulture, out var blocks) ? $" It has {GamePackager.FormatSize(blocks * 1024)} free" : "";
        var needs = needed > 0 ? $"{(free.Length > 0 ? "," : "")} the game takes {GamePackager.FormatSize(needed)} and as much again while it is installed" : "";
        return $"There is no room for the game on {device.Model}.{free}{needs}{(free.Length + needs.Length > 0 ? "." : "")}";
    }

    private static AndroidDeviceException? Lost(AndroidDevice device, string said) =>
        said.Contains("unauthorized", StringComparison.Ordinal) ? new AndroidDeviceException(AndroidTrouble.Unauthorized, "Unlock the phone: it asks whether to allow debugging from this computer. Allow it, then try again.")
        : said.Contains("not found", StringComparison.Ordinal) && said.Contains("device", StringComparison.Ordinal) || said.Contains("offline", StringComparison.Ordinal) || said.Contains("no devices", StringComparison.Ordinal)
            ? new AndroidDeviceException(AndroidTrouble.Offline, $"{device.Model} is not connected any more. Plug the cable in again, or turn its Wi-Fi debugging on.") : null;

    private static string NoDevice() => $"""
        No phone is connected.
        1. On the phone open Settings > About phone and tap "Build number" seven times.
        2. In Settings > System > Developer options turn on "USB debugging".
        3. Connect it with a cable that carries data, and allow this computer when the phone asks.{(OperatingSystem.IsWindows() ? "\nIf it still is not here, Windows may miss the driver of the phone's maker." : "")}
        """;

    private static string Address(string text)
    {
        var address = text.Trim();
        return AddressPattern().IsMatch(address) ? address : throw new AndroidDeviceException(AndroidTrouble.Offline, $"'{address}' is no address of a phone: it looks like 192.168.1.20:37123.");
    }

    [GeneratedRegex(@"^(\[[0-9A-Fa-f:.%a-z]+\]|[A-Za-z0-9.-]+):[0-9]{1,5}\z")]
    private static partial Regex AddressPattern();

    private static string Quoted(string text) => $"'{text.Replace("'", "'\\''", StringComparison.Ordinal)}'";

    private static string Said(DotnetResult result) => result.StartError ?? result.Output.Trim();

    private static IEnumerable<string> Lines(string output) => output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => !l.StartsWith('*'));
}
