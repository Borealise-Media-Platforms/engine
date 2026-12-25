// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Microsoft's C++ runtime (<c>vcruntime140.dll</c>, <c>msvcp140.dll</c>): a fresh Windows does not have it. The engine's own
/// libraries need none (<see cref="GamePackager.UseOwnWindowsLibraries"/>); CefSharp, the embedded browser, imports it, and so may
/// a game's own libraries. Only licensed Visual Studio users may hand its files out, so the engine does not bring them:
/// whoever builds and may puts them in a folder (<see cref="FolderVariable"/>).
/// </summary>
public static partial class VisualCppRuntime
{
    public const string FolderVariable = "BRLS_VC_RUNTIME";

    /// <summary>
    /// Copies the runtime's libraries next to every native library of the game that imports them (Windows looks there
    /// first); a warning names the ones <paramref name="source"/> does not have.
    /// </summary>
    /// <param name="source">The folder with the x64 libraries; null when there is none.</param>
    public static IReadOnlyList<BuildDiagnostic> Ship(string packageDirectory, string? source)
    {
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var users = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { GamePackage.NativeFolder, GamePackager.ChromiumFolder }.Select(f => Path.Combine(packageDirectory, f)).Where(Directory.Exists))
        {
            var pending = new Queue<string>(Directory.EnumerateFiles(folder, "*.dll").Order(StringComparer.Ordinal).ToList());
            while (pending.TryDequeue(out var library))
            {
                foreach (var name in Imports(library).Where(i => RuntimeLibrary().IsMatch(i)).Select(i => i.ToLowerInvariant()))
                {
                    var target = Path.Combine(folder, name);
                    if (File.Exists(target))
                    {
                        continue;
                    }

                    if (source is null || !File.Exists(Path.Combine(source, name)))
                    {
                        missing.Add(name);
                        users.Add(Path.GetFileName(library));
                        continue;
                    }

                    File.Copy(Path.Combine(source, name), target);
                    pending.Enqueue(target); // msvcp140 imports vcruntime140
                }
            }
        }

        return missing.Count == 0 ? [] :
        [
            BuildDiagnostic.Warning("BRLB414", $"{string.Join(", ", users)} need {string.Join(", ", missing)}, which Windows does not come with: "
                + $"the game starts only where the Visual C++ Redistributable is installed. Set {FolderVariable} to a folder with these x64 libraries to ship them."),
        ];
    }

    /// <summary>The libraries <paramref name="file"/> loads with itself (its import table; not the delay-loaded ones).</summary>
    public static IReadOnlyList<string> Imports(string file)
    {
        using var pe = new PEReader(File.OpenRead(file));
        if (pe.PEHeaders.PEHeader is not { ImportTableDirectory: { Size: > 0 } table })
        {
            return [];
        }

        var names = new List<string>();
        var descriptors = pe.GetSectionData(table.RelativeVirtualAddress).GetReader();
        while (descriptors.RemainingBytes >= 20)
        {
            descriptors.ReadBytes(12); // lookup table, time stamp, forwarder chain
            var name = descriptors.ReadInt32();
            descriptors.ReadInt32();
            if (name == 0)
            {
                break;
            }

            var text = pe.GetSectionData(name).GetReader();
            names.Add(text.ReadUTF8(Math.Max(0, text.IndexOf(0))));
        }

        return names;
    }

    [GeneratedRegex(@"^(vcruntime|msvcp|concrt|vccorlib)\d+\w*\.dll$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RuntimeLibrary();
}
