// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Assets;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// What the Project panel does to the Assets folder, for the ImGui panel and the shell's alike: list a folder, create
/// assets in it (each under a free name, selected), make a prefab from a GameObject, move, rename and delete. Moves and
/// renames keep the asset's GUID. A failure is logged, not thrown. Folders are relative to Assets, "" for its root.
/// </summary>
internal sealed class ProjectActions(EditorContext context)
{
    private AssetDatabase Assets => context.Session.Assets;

    /// <summary>The C# scripts project's folder (outside Assets): the folder of <c>scripts.project</c>, or <c>Scripts</c>; null when there is none.</summary>
    public string? ScriptsRoot
    {
        get
        {
            var project = context.Session.Project;
            var folder = project.Scripts?.Project is { Length: > 0 } relative
                ? Path.GetDirectoryName(project.ResolveProjectFile(relative))
                : Path.Combine(project.RootDirectory, "Scripts");
            return folder is not null && Directory.Exists(folder) ? folder : null;
        }
    }

    public static bool IsBuildOutput(string folder) => Path.GetFileName(folder) is "bin" or "obj" or ".vs" or ".vscode";

    public static string Combine(string folder, string name) => folder.Length == 0 ? name : $"{folder}/{name}";

    /// <summary>A folder's subfolders and asset files (no metadata or temporary files), sorted; a missing folder lists the root.</summary>
    public (string Folder, string[] Folders, string[] Files) List(string folder)
    {
        var full = folder.Length == 0 ? Assets.AssetsDirectory : AssetPaths.Resolve(Assets.AssetsDirectory, folder);
        if (!Directory.Exists(full))
        {
            (folder, full) = ("", Assets.AssetsDirectory);
        }

        return (folder,
            [.. Directory.GetDirectories(full).Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase)!],
            [.. Directory.GetFiles(full).Select(Path.GetFileName)
                .Where(f => !f!.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(AssetDatabase.MetaExtension, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)!]);
    }

    /// <summary>A path in <paramref name="folder"/> no file has yet: "name.ext", then "name 1.ext", "name 2.ext"...</summary>
    public string FreePath(string folder, string name, string extension)
    {
        var path = Combine(folder, name + extension);
        for (var i = 1; File.Exists(Path.Combine(Assets.AssetsDirectory, path)); i++)
        {
            path = Combine(folder, $"{name} {i}{extension}");
        }

        return path;
    }

    public void CreateParticleSystem(string folder)
    {
        var path = FreePath(folder, "New Particle System", Particles.ParticleSystemAsset.Extension);
        Try($"Create particle system {path}", () => context.Session.Selection.SelectAsset(Assets.WriteText(path, Particles.ParticleSystemAsset.Serialize(new Particles.ParticleSystemSettings()))));
    }

    public void CreateMaterial(string folder)
    {
        var path = FreePath(folder, "New Material", ".mnvtmat");
        Try($"Create material {path}", () => context.Session.Selection.SelectAsset(Assets.WriteText(path, Services.MaterialDocument.NewStandardMaterialJson())));
    }

    /// <summary>A new animator controller with one state, opened in the Animator.</summary>
    public void CreateAnimatorController(string folder) =>
        CreateDocument(FreePath(folder, "New Animator", ".mnvtanimator"), "animator controller", Services.AnimatorControllerDocument.CreateNew, full => context.OpenAnimatorRequest = full);

    /// <summary>A new full-screen layout, opened in the UI Editor.</summary>
    public void CreateUILayout(string folder) =>
        CreateDocument(FreePath(folder, "New UI", ".mnvtui"), "UI layout", Services.UILayoutDocument.CreateNew, full => context.OpenUILayoutRequest = full);

    public void CreatePrefab(GameObject gameObject, string folder)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        var path = FreePath(folder, string.Concat(gameObject.Name.Split(Path.GetInvalidFileNameChars())), ".mnvtprefab");
        Try($"Create prefab {path}", () =>
        {
            context.Session.Selection.SelectAsset(context.Session.CreatePrefab(gameObject, path));
            EditorLog.PrefabCreated(context.Logger, path, gameObject.Name);
        });
    }

    /// <summary>Moves the asset at <paramref name="assetPath"/> into <paramref name="folder"/>; false when nothing moved.</summary>
    public bool MoveInto(string assetPath, string folder)
    {
        var target = Combine(folder, Path.GetFileName(assetPath));
        if (!Assets.TryGetGuid(assetPath, out var guid) || string.Equals(target, assetPath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Try($"Move {assetPath}", () => Assets.Move(guid, target));
        return true;
    }

    /// <summary>Gives the asset a new file name in its folder.</summary>
    public void Rename(Guid guid, string name)
    {
        if (Assets.Get(guid) is { } record)
        {
            var folder = Path.GetDirectoryName(record.Path)?.Replace('\\', '/') ?? "";
            Try($"Rename {record.Path}", () => Assets.Move(guid, Combine(folder, name)));
        }
    }

    public void Delete(Guid guid)
    {
        if (Assets.Get(guid) is { } record)
        {
            Try($"Delete {record.Path}", () => Assets.Delete(guid));
            context.Session.Selection.Clear();
        }
    }

    private void CreateDocument(string path, string what, Action<string> create, Action<string> open)
    {
        var full = Path.Combine(Assets.AssetsDirectory, path);
        Try($"Create {what} {path}", () =>
        {
            create(full);
            Assets.Refresh();
            if (Assets.TryGetGuid(path, out var guid))
            {
                context.Session.Selection.SelectAsset(guid);
            }

            open(full);
        });
    }

    private void Try(string action, Action operation)
    {
        try
        {
            operation();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            EditorLog.ActionFailed(context.Logger, ex, action);
        }
    }
}
