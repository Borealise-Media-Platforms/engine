// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>A kind of file to choose from: <c>new FileKind("Pictures", "png", "jpg")</c>.</summary>
/// <param name="Name">What people read.</param>
/// <param name="Extensions">Without the dot.</param>
public sealed record FileKind(string Name, params string[] Extensions);

/// <summary>The system's own windows for choosing a file, provided by the host.</summary>
public interface IFileDialogs
{
    Task<string?> OpenAsync(string title, IReadOnlyList<FileKind> kinds);

    Task<string?> SaveAsync(string title, string suggestedName, IReadOnlyList<FileKind> kinds);
}

/// <summary>
/// Asks the user for a file with the system's own window. Awaited in a component, the code goes on in the scene:
/// <c>if (await FileDialog.OpenAsync("Open a list", new FileKind("Lists", "json")) is { } path) Load(path);</c>
/// The app keeps running meanwhile.
/// </summary>
public static class FileDialog
{
    private static IFileDialogs? _host;

    /// <summary>False in a browser, on Android, and on a Linux without zenity or kdialog: hide the buttons that need it.</summary>
    public static bool Available => _host is not null;

    /// <summary>The full path of a file that exists; null when the user changed their mind.</summary>
    /// <exception cref="NotSupportedException">Not <see cref="Available"/>.</exception>
    public static Task<string?> OpenAsync(string title, params FileKind[] kinds) => Host.OpenAsync(title, kinds);

    /// <summary>Where to save, with the first kind's extension when none was typed; null when the user changed their mind. The system asks before a file is replaced.</summary>
    /// <exception cref="NotSupportedException">Not <see cref="Available"/>.</exception>
    public static Task<string?> SaveAsync(string title, string suggestedName, params FileKind[] kinds) => Host.SaveAsync(title, suggestedName, kinds);

    /// <summary>For the host; null when it has none.</summary>
    public static void SetHost(IFileDialogs? host) => _host = host;

    private static IFileDialogs Host => _host ?? throw new NotSupportedException("There are no file dialogs here. Ask FileDialog.Available first.");
}
