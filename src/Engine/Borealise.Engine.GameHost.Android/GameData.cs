// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-02.

using Android.Content.Res;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.GameHost;

/// <summary>
/// The game's packages ship in the APK's assets, which are not files; the runtime reads <c>&lt;Game&gt;_Data</c> from a
/// folder, so it is copied to the app's own files once per build (the manifest differs between builds). The signed
/// manifest is still checked at every start, as on the desktop.
/// </summary>
internal static class GameData
{
    /// <summary>Copies the data folder out of the APK when it changed; returns the folder that holds it.</summary>
    public static string Prepare(AssetManager assets, string filesDirectory)
    {
        var folder = GamePackage.DataFolder(typeof(GameData).Assembly.GetName().Name!);
        var target = Path.Combine(filesDirectory, folder);
        var manifest = Read(assets, folder + "/" + GamePackage.ManifestFile);
        var installed = Path.Combine(target, GamePackage.ManifestFile);
        if (File.Exists(installed) && File.ReadAllBytes(installed).AsSpan().SequenceEqual(manifest))
        {
            return filesDirectory;
        }

        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.CreateDirectory(target);
        foreach (var name in assets.List(folder) ?? [])
        {
            if (name == GamePackage.ManifestFile)
            {
                continue; // last, so an interrupted copy is redone at the next start
            }

            using var source = assets.Open(folder + "/" + name);
            using var file = File.Create(Path.Combine(target, name));
            source.CopyTo(file);
        }

        File.WriteAllBytes(installed, manifest);
        return filesDirectory;
    }

    private static byte[] Read(AssetManager assets, string path)
    {
        using var source = assets.Open(path);
        using var memory = new MemoryStream();
        source.CopyTo(memory);
        return memory.ToArray();
    }
}
