// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// The Project view's menus, as the ImGui panel had them: on an entry, opening text files (Script Editor, external
/// editor, file manager), Build content bundle for a prefab, Rename, Reimport and Delete (the last two asking first, in a
/// flyout); on the list's background, Create (animator controller, UI layout, material, particle system, and a prefab of
/// the selected GameObject, which the ImGui panel made from a Hierarchy drag).
/// </summary>
internal sealed class ProjectMenus(EditorApp editor, ProjectActions actions, Control anchor, Func<string> folder, Action changed)
{
    private EditorContext Context => editor.ShellContext;

    public ContextMenu For(ProjectEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var items = new List<Control>();
        if (entry.IsText)
        {
            var full = entry.InScripts ? entry.Path : Context.Session.Assets.FullPath(entry.Guid!.Value);
            items.Add(Item(Icons.FileCode, "Open in Script Editor", () => Context.OpenScriptInternallyRequest = full));
            items.Add(Item(Icons.ExternalLink, "Open in External Editor", () => Context.OpenExternally(full)));
            items.Add(Item(Icons.FolderOpen, OperatingSystem.IsWindows() ? "Show in Explorer" : "Show in File Manager", () =>
            {
                if (Services.FileManager.Show(full) is { } error)
                {
                    Context.ExternalEditorError = error;
                }
            }));
        }

        if (entry.Guid is { } guid)
        {
            if (items.Count > 0)
            {
                items.Add(new Separator());
            }

            if (entry.Type == Borealise.Engine.Serialization.AssetTypes.Prefab)
            {
                items.Add(Item(Icons.Package, "Build content bundle...", () => BuildBundle(entry.Path)));
            }

            items.Add(Item(Icons.TextCursorInput, "Rename...", () => Rename(guid, entry.Name)));
            items.Add(Item(Icons.RefreshCw, "Reimport", () => Context.Session.Assets.Reimport(guid)));
            items.Add(Item(Icons.Trash2, "Delete...", () => Delete(guid, entry.Path)));
        }

        return new ContextMenu { ItemsSource = items };
    }

    public ContextMenu Background()
    {
        var create = new MenuItem { Header = "Create" };
        create.Items.Add(Item(Icons.Workflow, "Animator Controller", () => actions.CreateAnimatorController(folder())));
        create.Items.Add(Item(Icons.LayoutTemplate, "UI Layout", () => actions.CreateUILayout(folder())));
        create.Items.Add(Item(Icons.Palette, "Material", () => actions.CreateMaterial(folder())));
        create.Items.Add(Item(Icons.Sparkles, "Particle System", () => actions.CreateParticleSystem(folder())));
        var prefab = Item(Icons.Package, "Prefab from Selection", () =>
        {
            if (Context.Selected is { } selected)
            {
                actions.CreatePrefab(selected, folder());
            }
        });
        prefab.IsEnabled = Context.Selected is not null;
        create.Items.Add(prefab);
        return new ContextMenu { ItemsSource = new[] { create } };
    }

    private void Rename(Guid guid, string name)
    {
        var text = new TextBox { Text = name, Width = 280 };
        text.AttachedToVisualTree += (_, _) =>
        {
            text.Focus();
            text.SelectAll();
        };
        Show("Rename asset", [text], "Rename", () =>
        {
            actions.Rename(guid, text.Text ?? name);
            return true;
        });
    }

    private void Delete(Guid guid, string path)
    {
        var lines = new List<Control> { new TextBlock { Text = $"Delete '{path}'? This cannot be undone." } };
        var dependents = Context.Session.Assets.GetDependents(guid);
        if (dependents.Count > 0)
        {
            lines.Add(new TextBlock { Text = $"Referenced by {dependents.Count} asset(s); those references will break:", Foreground = ShellTheme.Warning });
            lines.AddRange(dependents.Select(d => new TextBlock { Text = "  " + d.Path, Foreground = ShellTheme.Muted }));
        }

        Show("Delete asset", lines, "Delete", () =>
        {
            actions.Delete(guid);
            return true;
        });
    }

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
                return false; // both are needed, as the ImGui dialog's disabled Build said
            }

            Context.BundleRequest = new Borealise.Engine.Build.BundleRequest(prefab, kind.Text.Trim(), name.Text.Trim(),
                Provided: (provided.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return true;
        });
    }

    /// <summary>A flyout at the pointer: a title, the controls, then the action (closing it when <paramref name="run"/> says so) and Cancel.</summary>
    private void Show(string title, IEnumerable<Control> body, string action, Func<bool> run)
    {
        var panel = new StackPanel { Spacing = 8, MaxWidth = 460 };
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.Pointer };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        panel.Children.AddRange(body);
        var ok = new Button { Content = action, Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        var cancel = new Button { Content = "Cancel", Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) =>
        {
            if (run())
            {
                flyout.Hide();
            }
        };
        cancel.Click += (_, _) => flyout.Hide();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.AddRange([ok, cancel]);
        panel.Children.Add(buttons);
        flyout.Closed += (_, _) => changed();
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    private MenuItem Item(string icon, string header, Action run)
    {
        var item = new MenuItem { Header = header, Icon = new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont } };
        item.Click += (_, _) =>
        {
            run();
            changed();
        };
        return item;
    }
}
