// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// The Project view's menus and what its keys do: on an entry, opening it, showing it in the file manager, copying its
/// path, Build content bundle for a prefab, Rename, Reimport and Delete (Rename and Delete ask in a flyout); on the list's
/// background, Create (a folder, animator controller, UI layout, material, particle system, and a prefab of the selected
/// GameObject, which the ImGui panel made from a Hierarchy drag) and the folder shown.
/// </summary>
internal sealed class ProjectMenus(EditorApp editor, ProjectActions actions, Control anchor, Func<FolderKey> folder, Action<ProjectEntry> open, Action<IReadOnlyList<ProjectEntry>> duplicate, Action import, Action changed)
{
    private EditorContext Context => editor.ShellContext;

    /// <summary>The menu of what is picked.</summary>
    public ContextMenu For(IReadOnlyList<ProjectEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 1)
        {
            return For(entries[0]);
        }

        var several = new List<Control>();
        if (entries.All(e => e.Part is not null && e.Guid == entries[0].Guid) && entries[0].Guid is { } sheet)
        {
            several.Add(Item(Icons.Clapperboard, $"Make an animation of {entries.Count} cuts", () =>
            {
                var cuts = entries.Select(e => editor.ShellCut(e.Asset)).OfType<Borealise.Engine.Assets.SpriteCut>().ToList();
                if (actions.CreateSpriteAnimation((Path.GetDirectoryName(entries[0].Path) ?? "").Replace('\\', '/'), sheet, cuts) is { } problem)
                {
                    EditorLog.Warning(Context.Logger, problem);
                }
            }));
        }

        if (entries.Any(CanDuplicate))
        {
            several.Add(Item(Icons.Copy, "Duplicate", () => duplicate(entries), "Ctrl+D"));
        }

        if (entries.Any(e => e.Guid is not null && e.Part is null))
        {
            several.Add(Item(Icons.RefreshCw, "Reimport", () =>
            {
                foreach (var guid in entries.Select(e => e.Guid).OfType<Guid>())
                {
                    Context.Session.Assets.Reimport(guid);
                }
            }));
        }

        if (entries.All(CanChange))
        {
            several.Add(Item(Icons.Trash2, $"Delete {entries.Count} files...", () => Delete(entries), "Delete"));
        }

        return new ContextMenu { ItemsSource = several };
    }

    private ContextMenu For(ProjectEntry entry)
    {
        var full = FullPath(entry);
        var items = new List<Control>();
        if (entry.IsText)
        {
            items.Add(Item(Icons.FileCode, "Open in Script Editor", () => Context.OpenScriptInternallyRequest = full));
            items.Add(Item(Icons.ExternalLink, "Open in External Editor", () => Context.OpenExternally(full)));
        }
        else
        {
            items.Add(Item(Icons.FolderOpen, "Open", () => open(entry)));
        }

        items.AddRange(OnDisk(full));
        if (entry.Type == Borealise.Engine.Serialization.AssetTypes.Prefab)
        {
            items.Add(new Separator());
            items.Add(Item(Icons.Plus, "Create Variant", () =>
            {
                if (entry.Guid is { } of && actions.CreateVariant(of) is { } made)
                {
                    Context.Session.Selection.SelectAsset(made);
                    changed();
                }
            }));
            items.Add(Item(Icons.Package, "Build content bundle...", () => BuildBundle(entry.Path)));
        }

        if (CanChange(entry))
        {
            items.Add(new Separator());
            items.Add(Item(Icons.TextCursorInput, "Rename...", () => Rename(entry), "F2"));
            if (CanDuplicate(entry))
            {
                items.Add(Item(Icons.Copy, "Duplicate", () => duplicate([entry]), "Ctrl+D"));
            }

            if (entry.Guid is { } guid)
            {
                items.Add(Item(Icons.RefreshCw, "Reimport", () => Context.Session.Assets.Reimport(guid)));
            }

            items.Add(Item(Icons.Trash2, "Delete...", () => Delete([entry]), "Delete"));
        }

        return new ContextMenu { ItemsSource = items };
    }

    public ContextMenu Background()
    {
        var here = folder();
        var items = new List<Control>();
        if (!here.InScripts)
        {
            var create = new MenuItem { Header = "Create" };
            create.Items.Add(Item(Icons.Folder, "Folder", CreateFolder));
            create.Items.Add(Item(Icons.Clapperboard, "Sprite Animation", () => actions.CreateSpriteAnimation(here.Relative)));
            create.Items.Add(Item(Icons.Workflow, "Animator Controller", () => actions.CreateAnimatorController(here.Relative)));
            create.Items.Add(Item(Icons.MessageSquare, "Conversation", () => actions.CreateConversation(here.Relative)));
            create.Items.Add(Item(Icons.LayoutTemplate, "UI Layout", () => actions.CreateUILayout(here.Relative)));
            create.Items.Add(Item(Icons.Grid3x3, "Tile Set", () => actions.CreateTileSet(here.Relative)));
            create.Items.Add(Item(Icons.Palette, "Material", () => actions.CreateMaterial(here.Relative)));
            create.Items.Add(Item(Icons.Video, "Camera Picture", () => actions.CreateCameraPicture(here.Relative)));
            create.Items.Add(Item(Icons.Sparkles, "Particle System", () => actions.CreateParticleSystem(here.Relative)));
            var prefab = Item(Icons.Package, "Prefab from Selection", () =>
            {
                if (Context.Selected is { } selected)
                {
                    actions.CreatePrefab(selected, here.Relative);
                }
            });
            prefab.IsEnabled = Context.Selected is not null;
            create.Items.Add(prefab);
            items.Add(create);
        }

        items.Add(Item(Icons.Plus, "Import Files...", import));
        items.AddRange(OnDisk(Path.Combine(here.InScripts ? actions.ScriptsRoot! : Context.Session.Assets.AssetsDirectory, here.Relative)));
        return new ContextMenu { ItemsSource = items };
    }

    /// <summary>Whether Rename and Delete are offered: not for build files of the scripts, nor for a file that is no asset yet.</summary>
    public static bool CanChange(ProjectEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.InScripts ? !entry.IsFolder && Path.GetExtension(entry.Name).Equals(".cs", StringComparison.OrdinalIgnoreCase) : entry.IsFolder || (entry.Guid is not null && entry.Part is null);
    }

    /// <summary>Whether Duplicate is offered: not for scripts, where a second class of the same name would not compile.</summary>
    public static bool CanDuplicate(ProjectEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return !entry.InScripts && CanChange(entry);
    }

    public void Rename(ProjectEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var stem = entry.IsFolder ? entry.Name : Path.GetFileNameWithoutExtension(entry.Name);
        var text = new TextBox { Text = stem, Width = 280 };
        text.AttachedToVisualTree += (_, _) =>
        {
            text.Focus();
            text.SelectAll();
        };
        Show(entry.IsFolder ? "Rename folder" : $"Rename (it stays a {Path.GetExtension(entry.Name)} file)", [text], "Rename", () =>
        {
            if (ProjectActions.NewName(entry.IsFolder ? "" : entry.Name, text.Text ?? "") is not { } name)
            {
                return "That cannot be a file's name.";
            }

            var done = name == entry.Name
                || (entry.InScripts ? actions.RenameScript(entry.Path, name)
                : entry.IsFolder ? actions.RenameFolder(entry.Path, name)
                : actions.Rename(entry.Guid!.Value, name));
            return done ? null : "It could not be renamed; the Console says why.";
        });
    }

    public void Delete(IReadOnlyList<ProjectEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var assets = Context.Session.Assets;
        string[] paths = [.. entries.Where(e => !e.InScripts).Select(e => e.Path)];
        bool Goes(string asset) => paths.Any(p => Services.ProjectFiles.IsInside(asset, p));
        var going = assets.Assets.Where(a => Goes(a.Path)).Select(a => a.Guid).ToHashSet();
        var inFolders = going.Count - entries.Count(e => e.Guid is not null);
        var what = entries.Count == 1 ? $"'{(entries[0].InScripts ? entries[0].Name : entries[0].Path)}'" : $"these {entries.Count}";
        var lines = new List<Control> { new TextBlock { Text = $"Delete {what}{(inFolders > 0 ? $" and the {inFolders} asset(s) in {(entries.Count(e => e.IsFolder) == 1 ? "the folder" : "the folders")}" : "")}? You can bring {(entries.Count == 1 ? "it" : "them")} back from the trash.", TextWrapping = Avalonia.Media.TextWrapping.Wrap } };
        if (entries.Count > 1)
        {
            lines.Add(new TextBlock { Text = string.Join('\n', entries.Take(8).Select(e => "  " + e.Name)) + (entries.Count > 8 ? $"\n  and {entries.Count - 8} more" : ""), Foreground = ShellTheme.Muted });
        }

        if (Context.Session.GameAssets.Where(Goes).Distinct().ToList() is { Count: > 0 } needed)
        {
            lines.Add(new TextBlock { Text = $"The project itself needs {string.Join(", ", needed)} and does not open without it. Choose another in Edit > Project Settings first.", Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }

        var dependents = going.SelectMany(assets.GetDependents).Where(d => !going.Contains(d.Guid)).DistinctBy(d => d.Guid).ToList();
        if (dependents.Count > 0)
        {
            lines.Add(new TextBlock { Text = $"Referenced by {dependents.Count} asset(s); those references will break:", Foreground = ShellTheme.Warning });
            lines.AddRange(dependents.Take(8).Select(d => new TextBlock { Text = "  " + d.Path, Foreground = ShellTheme.Muted }));
        }

        Show("Delete", lines, "Delete", () =>
        {
            var done = paths.Length == 0 || actions.Delete(paths);
            foreach (var script in entries.Where(e => e.InScripts))
            {
                done &= actions.DeleteScript(script.Path);
            }

            return done ? null : "Not everything could be deleted; the Console says why.";
        });
    }

    private void CreateFolder()
    {
        if (actions.CreateFolder(folder().Relative) is { } path)
        {
            Rename(new ProjectEntry(Path.GetFileName(path), path, IsFolder: true, InScripts: false)); // a name for it at once
        }
    }

    private string FullPath(ProjectEntry entry) => entry.InScripts
        ? Path.IsPathRooted(entry.Path) ? entry.Path : Path.Combine(actions.ScriptsRoot!, entry.Path)
        : Path.Combine(Context.Session.Assets.AssetsDirectory, entry.Path);

    private MenuItem[] OnDisk(string full) =>
    [
        Item(Icons.FolderOpen, OperatingSystem.IsWindows() ? "Show in Explorer" : "Show in File Manager", () => editor.ShellShowInFiles(full)),
        Item(Icons.Copy, "Copy Path", () => Context.Window.ClipboardText = Path.GetFullPath(full)),
    ];

    /// <summary>The prefab as the root of a content bundle: its name, its kind and the folders the game already ships.</summary>
    private void BuildBundle(string prefab)
    {
        TextBox Field(string text, string tip)
        {
            var box = new TextBox { Text = text, Width = 320 };
            ToolTip.SetTip(box, tip);
            return box;
        }

        var name = Field(Path.GetFileNameWithoutExtension(prefab), "The bundle's name");
        var kind = Field("", "What the bundle is for, as the game expects it (for example borealise.world).");
        var provided = Field("", "Folders (relative to Assets, comma separated) whose assets the game already ships, such as an SDK's: referenced, not packaged.");
        Control[] body =
        [
            new TextBlock { Text = $"Root prefab: Assets/{prefab}" },
            new TextBlock { Text = "No code: scripts cannot go in a bundle. The game decides which components its prefabs may create.", Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            new TextBlock { Text = "Name" }, name, new TextBlock { Text = "Kind" }, kind, new TextBlock { Text = "Provided folders" }, provided,
        ];
        Show("Build content bundle", body, "Build", () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(kind.Text))
            {
                return "A name and a kind are needed.";
            }

            Context.BundleRequest = new Borealise.Engine.Build.BundleRequest(prefab, kind.Text.Trim(), name.Text.Trim(),
                Provided: (provided.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return null;
        });
    }

    /// <summary>A flyout at the pointer: a title, the controls, then the action (closing it unless <paramref name="run"/> says what is wrong), also with Enter, and Cancel.</summary>
    private void Show(string title, IEnumerable<Control> body, string action, Func<string?> run)
    {
        var panel = new StackPanel { Spacing = 8, MaxWidth = 460 };
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.Pointer };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        panel.Children.AddRange(body);
        var ok = new Button { Content = action, Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        var cancel = new Button { Content = "Cancel", Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        var problem = new TextBlock { Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
        void Run()
        {
            problem.Text = run();
            problem.IsVisible = problem.Text is not null;
            if (problem.Text is null)
            {
                flyout.Hide();
            }
        }

        ok.Click += (_, _) => Run();
        panel.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && e.Source is TextBox)
            {
                Run();
                e.Handled = true;
            }
        };
        ok.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!panel.Children.OfType<TextBox>().Any())
            {
                cancel.Focus(); // a question without a field: the keyboard starts on the answer that loses nothing
            }
        });
        cancel.Click += (_, _) => flyout.Hide();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.AddRange([ok, cancel]);
        panel.Children.AddRange([problem, buttons]);
        flyout.Closed += (_, _) => changed();
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    private MenuItem Item(string icon, string header, Action run, string? key = null)
    {
        var item = new MenuItem { Header = header, Icon = new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont } };
        item.Click += (_, _) =>
        {
            run();
            changed();
        };
        if (key is not null)
        {
            item.InputGesture = Avalonia.Input.KeyGesture.Parse(key); // shown; the view's keys do it (ProjectView)
        }

        return item;
    }
}
