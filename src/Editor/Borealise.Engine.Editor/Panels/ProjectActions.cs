// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;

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

    /// <summary>All folders and files under one. What cannot be read, or goes away meanwhile, is left out.</summary>
    public static (string[] Folders, string[] Files) Everything(string root, bool skipBuildOutput = false)
    {
        var (folders, files, left) = (new List<string>(), new List<string>(), new Stack<string>([root]));
        while (left.TryPop(out var folder))
        {
            try
            {
                files.AddRange(Directory.GetFiles(folder));
                foreach (var inside in Directory.GetDirectories(folder).Where(d => !skipBuildOutput || !IsBuildOutput(d)))
                {
                    folders.Add(inside);
                    if (!File.GetAttributes(inside).HasFlag(FileAttributes.ReparsePoint)) // a link may lead back here
                    {
                        left.Push(inside);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the rest is still found
            }
        }

        return ([.. folders], [.. files]);
    }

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
        var path = FreePath(folder, "New Material", ".brlsmat");
        Try($"Create material {path}", () => context.Session.Selection.SelectAsset(Assets.WriteText(path, Services.MaterialDocument.NewStandardMaterialJson())));
    }

    /// <summary>A new picture for a camera to draw into; its settings are in Properties.</summary>
    public void CreateCameraPicture(string folder)
    {
        var path = FreePath(folder, "New Camera Picture", Serialization.CameraPicture.Extension);
        Try($"Create camera picture {path}", () => context.Session.Selection.SelectAsset(Assets.WriteText(path, new Serialization.CameraPicture().ToJson())));
    }

    /// <summary>A new animator controller with one state, opened in the Animator.</summary>
    public void CreateAnimatorController(string folder) =>
        CreateDocument(FreePath(folder, "New Animator", ".brlsanimator"), "animator controller", Services.AnimatorControllerDocument.CreateNew, full => context.OpenAnimatorRequest = full);

    /// <summary>A new sprite animation, opened in its editor; with a texture it is cut as it seems to be meant.</summary>
    public void CreateSpriteAnimation(string folder, Guid texture = default)
    {
        var name = Assets.TryGetPath(texture, out var picture) ? Path.GetFileNameWithoutExtension(picture) : "New Animation";
        if (CreateAnimation(folder, name, Services.SpriteAnimationDocument.NewJson(Cut(texture))) is { } guid)
        {
            context.OpenSpriteAnimationRequest = Assets.FullPath(guid);
        }
    }

    /// <summary>A new sprite animation of pictures cut out of one texture, in this order, opened in its editor. Says why when it cannot be made.</summary>
    public string? CreateSpriteAnimation(string folder, Guid texture, IReadOnlyList<SpriteCut> cuts)
    {
        ArgumentNullException.ThrowIfNull(cuts);
        try
        {
            var image = Graphics.Image.Load(Assets.FullPath(texture));
            if (Services.SpriteSheet.Of(image.Width, image.Height, [.. cuts.Select(c => c.Rect)]) is not var (sheet, cells))
            {
                return "An animation needs cuts of one size that stand in a grid.";
            }

            if (CreateAnimation(folder, cuts[0].Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd('_', '-', ' ') is { Length: > 0 } name ? name : cuts[0].Name, sheet.ClipJson(texture, cells)) is { } guid)
            {
                context.OpenSpriteAnimationRequest = Assets.FullPath(guid);
                return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            EditorLog.ActionFailed(context.Logger, ex, "Read the sheet");
        }

        return "It could not be made; the Console says why.";
    }

    /// <summary>How a texture seems to be cut into frames; the usual size when it cannot be read.</summary>
    public Services.SheetGrid Cut(Guid texture)
    {
        try
        {
            if (Assets.TryGetPath(texture, out var path))
            {
                var image = Graphics.Image.Load(Path.Combine(Assets.AssetsDirectory, path));
                return Services.SheetGrid.Guess(texture, image.Width, image.Height);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            EditorLog.ActionFailed(context.Logger, ex, "Read the sheet");
        }

        return new Services.SheetGrid(texture, 16, 16, 1);
    }

    /// <summary>Writes an animator controller with one state under a free name; null when that failed (logged).</summary>
    public Guid? CreateController(string folder, string name, AssetRef clip)
    {
        Guid? guid = null;
        var path = FreePath(folder, string.Concat(name.Split(Path.GetInvalidFileNameChars())), Serialization.AnimatorControllerDefinition.Extension);
        Try($"Create animator controller {path}", () => guid = Assets.WriteText(path, Services.AnimatorControllerDocument.NewJson(clip.IsNone ? "" : clip.ToString())));
        return guid;
    }

    /// <summary>A new tile set, opened in the Tile Set editor.</summary>
    public void CreateTileSet(string folder) =>
        CreateDocument(FreePath(folder, "New Tile Set", TileSet.Extension), "tile set", Services.TileSetDocument.CreateNew, full => context.OpenTileSetRequest = full);

    /// <summary>Makes a tile set of a tilemap's own settings, next to its sheet, and gives it to the map. Its collider takes the shapes from there.</summary>
    public void MakeTileSet(Tilemap tilemap)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        var sheet = Assets.TryGetPath(tilemap.Texture.Guid, out var picture) ? picture.Replace('\\', '/') : tilemap.GameObject.Name;
        var path = FreePath(Path.GetDirectoryName(sheet)?.Replace('\\', '/') ?? "", string.Concat(Path.GetFileNameWithoutExtension(sheet).Split(Path.GetInvalidFileNameChars())), TileSet.Extension);
        Try($"Create tile set {path}", () =>
        {
            var collider = tilemap.GetComponent<TilemapCollider2D>();
            var guid = Assets.WriteText(path, Services.TileSetDocument.From(tilemap, collider?.IgnoredTiles ?? []).Serialize());
            tilemap.TileSet = new AssetRef(guid);
            if (collider is not null)
            {
                collider.IgnoredTiles = [];
            }

            context.Changed("Make a Tile Set");
            context.OpenTileSetRequest = Assets.FullPath(guid);
        });
    }

    /// <summary>A new conversation, opened in the Conversations window.</summary>
    public void CreateConversation(string folder)
    {
        var path = FreePath(folder, "New Conversation", ".txt");
        Try($"Create conversation {path}", () =>
        {
            context.OpenConversationRequest = Assets.WriteText(path, "Somebody: Hello! Who are you?\n* A friend. -> friend\n* Nobody. -> end\n\n== friend\nSomebody: Then come in.\n");
            context.Session.Selection.SelectAsset(context.OpenConversationRequest.Value);
        });
    }

    /// <summary>A new full-screen layout, opened in the UI Editor.</summary>
    public void CreateUILayout(string folder) =>
        CreateDocument(FreePath(folder, "New UI", ".brlsui"), "UI layout", Services.UILayoutDocument.CreateNew, full => context.OpenUILayoutRequest = full);

    /// <summary>Writes a sprite animation under a free name; null when that failed (logged).</summary>
    public Guid? CreateAnimation(string folder, string name, string json)
    {
        Guid? guid = null;
        var path = FreePath(folder, string.Concat(name.Split(Path.GetInvalidFileNameChars())), Serialization.SpriteAnimationClip.Extension);
        Try($"Create animation {path}", () => guid = Assets.WriteText(path, json));
        return guid;
    }

    /// <summary>A prefab that follows <paramref name="prefab"/> wherever nothing else is chosen in it, beside it.</summary>
    public Guid? CreateVariant(Guid prefab)
    {
        Guid? made = null;
        if (Assets.Get(prefab) is { } of)
        {
            var path = FreePath(Path.GetDirectoryName(of.Path)?.Replace('\\', '/') ?? "", Path.GetFileNameWithoutExtension(of.Path) + " Variant", ".brlsprefab");
            Try($"Create variant {path}", () => made = context.Session.CreateVariant(prefab, path));
        }

        return made;
    }

    /// <param name="variant">It goes on following the prefab the object is a copy of.</param>
    public void CreatePrefab(GameObject gameObject, string folder, bool variant = false)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        var path = FreePath(folder, string.Concat(gameObject.Name.Split(Path.GetInvalidFileNameChars())), ".brlsprefab");
        Try($"Create prefab {path}", () =>
        {
            var outside = PrefabLinks.PointsOutside(context.Session, gameObject);
            context.Session.Selection.SelectAsset(context.Session.CreatePrefab(gameObject, path, variant));
            context.Changed("Create Prefab"); // the object is the prefab's copy now
            EditorLog.PrefabCreated(context.Logger, path, gameObject.Name);
            if (outside.Count > 0)
            {
                EditorLog.PrefabLeftOutside(context.Logger, gameObject.Name, string.Join(", ", outside));
            }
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

        return Try($"Move {assetPath}", () =>
        {
            Assets.Move(guid, target);
            context.AssetMoved(assetPath, target);
        });
    }

    /// <summary>Moves files and folders of Assets (paths relative to it) into <paramref name="folder"/>; what could not go there, and why.</summary>
    public IReadOnlyList<string> MoveInto(IReadOnlyList<string> paths, string folder)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var root = Assets.AssetsDirectory;
        var (moved, problems) = ProjectFiles.Move(paths.Select(p => AssetPaths.Resolve(root, p)), folder.Length == 0 ? root : AssetPaths.Resolve(root, folder));
        if (moved.Count > 0)
        {
            Try("Look at the files again", () => Assets.Refresh());
            foreach (var (from, to) in moved)
            {
                Try($"Follow {to}", () => context.AssetMoved(AssetPaths.ToRelative(root, from), AssetPaths.ToRelative(root, to)));
            }
        }

        return problems;
    }

    /// <summary>Puts a copy beside each file or folder of Assets; the paths of the copies. A failure is logged.</summary>
    public IReadOnlyList<string> Duplicate(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var root = Assets.AssetsDirectory;
        var copies = new List<string>();
        foreach (var path in ProjectFiles.Topmost(paths.Select(p => AssetPaths.Resolve(root, p))))
        {
            Try($"Duplicate {path}", () => copies.Add(AssetPaths.ToRelative(root, ProjectFiles.Duplicate(path))));
        }

        return copies;
    }

    /// <summary>Deletes files and folders of Assets, all in one go.</summary>
    public bool Delete(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var done = Try($"Delete {string.Join(", ", paths)}", () =>
        {
            var full = ProjectFiles.Topmost(paths.Select(p => AssetPaths.Resolve(Assets.AssetsDirectory, p)));
            ToTrash([.. full.SelectMany(p => new[] { p, p + AssetDatabase.MetaExtension })]);
        });
        Try("Look at the files again", () => Assets.Refresh()); // some may be gone also when one could not go
        context.Session.Selection.Clear();
        return done;
    }

    /// <summary>
    /// The file's name with <paramref name="typed"/> for the part before its extension, which stays: without it the asset
    /// would no longer be one of its kind. Null when no file can be called that.
    /// </summary>
    public static string? NewName(string name, string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var extension = Path.GetExtension(name);
        var stem = typed.Trim();
        if (extension.Length > 0 && stem.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            stem = stem[..^extension.Length].TrimEnd();
        }

        // The project may be opened on Windows tomorrow: what is no name there is none here either.
        return stem.Trim('.').Length == 0 || stem.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 || stem.Any(char.IsControl) ? null : stem + extension;
    }

    /// <summary>Gives the asset a new file name in its folder; false when that failed.</summary>
    public bool Rename(Guid guid, string name) =>
        Assets.Get(guid) is { } record && Try($"Rename {record.Path}", () =>
        {
            var (from, to) = (record.Path, Combine(Folder(record.Path), name));
            Assets.Move(guid, to);
            context.AssetMoved(from, to);
        });

    /// <summary>A new folder under a free name; its path, or null when that failed.</summary>
    public string? CreateFolder(string folder)
    {
        var path = Combine(folder, "New Folder");
        for (var i = 1; Directory.Exists(Path.Combine(Assets.AssetsDirectory, path)); i++)
        {
            path = Combine(folder, $"New Folder {i}");
        }

        return Try($"Create folder {path}", () => Directory.CreateDirectory(AssetPaths.Resolve(Assets.AssetsDirectory, path))) ? path : null;
    }

    /// <summary>Renames a folder of Assets with all in it; the assets keep their GUIDs, which their metadata beside them hold.</summary>
    public bool RenameFolder(string folder, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        var target = Combine(Folder(folder), name);
        return target == folder || Try($"Rename {folder}", () =>
        {
            Directory.Move(AssetPaths.Resolve(Assets.AssetsDirectory, folder), AssetPaths.Resolve(Assets.AssetsDirectory, target));
            Assets.Refresh();
            context.AssetMoved(folder, target);
        });
    }

    /// <summary>Deletes a folder of Assets with all in it.</summary>
    public bool DeleteFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder); // never Assets itself
        return Try($"Delete {folder}", () =>
        {
            var full = AssetPaths.Resolve(Assets.AssetsDirectory, folder);
            ToTrash(full, full + AssetDatabase.MetaExtension);
            Assets.Refresh();
            context.Session.Selection.Clear();
        });
    }

    /// <summary>Renames a file of the C# scripts project (its full path).</summary>
    public bool RenameScript(string file, string name) => Try($"Rename {file}", () =>
    {
        var to = Path.Combine(Path.GetDirectoryName(file)!, name);
        File.Move(file, to);
        context.ScriptMoved(file, to);
    });

    /// <summary>Deletes a file of the C# scripts project (its full path).</summary>
    public bool DeleteScript(string file) => Try($"Delete {file}", () => ToTrash(file));

    private void ToTrash(params string[] files) => Trash.Move(files, Path.Combine(context.Session.Project.RootDirectory, "Library", "Trash"));

    private static string Folder(string path) => Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";

    public void Delete(Guid guid)
    {
        if (Assets.Get(guid) is { } record)
        {
            Try($"Delete {record.Path}", () =>
            {
                var full = AssetPaths.Resolve(Assets.AssetsDirectory, record.Path);
                ToTrash(full, full + AssetDatabase.MetaExtension);
                Assets.Refresh();
            });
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

    private bool Try(string action, Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or Newtonsoft.Json.JsonException)
        {
            EditorLog.ActionFailed(context.Logger, ex, action);
            return false;
        }
    }
}
