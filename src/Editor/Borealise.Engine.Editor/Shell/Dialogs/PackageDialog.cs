// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Borealise.Engine.Build;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// File > Import Package..., as the ImGui dialog had it: choose a package (a path, the file picker, or one found in
/// Downloads and on the Desktop), see what it adds, replaces and removes and whether it carries code that will run
/// here, then import it.
/// </summary>
internal sealed class PackageDialog : ShellDialog
{
    private readonly PackageImportSession _session;
    private readonly StackPanel _body = new() { Spacing = 8, Margin = new Thickness(16) };

    public PackageDialog(PackageImportSession session)
        : base("Import package", 660)
    {
        _session = session;
        Content = _body;
        Closed += (_, _) => _session.Dispose();
        Refresh();
    }

    private void Refresh()
    {
        _body.Children.Clear();
        if (_session.Plan is { } plan)
        {
            ShowPlan(plan);
        }
        else
        {
            ShowChoose();
        }

        _body.Children.AddRange(_session.Errors.Select(e => new TextBlock { Text = e, Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap }));
        _body.Children.Add(Buttons());
    }

    private void ShowChoose()
    {
        var path = new TextBox { PlaceholderText = "Package file (.brlsbundle)" };
        var open = new Button { Content = "Open" };
        open.Click += (_, _) => Load(path.Text);
        path.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Load(path.Text);
            }
        };
        var browse = new Button { Content = "Browse..." };
        browse.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import package",
                FileTypeFilter = [new FilePickerFileType("Packages") { Patterns = ["*" + Bundles.ContentBundleFile.Extension] }],
            }).ConfigureAwait(true);
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } local)
            {
                Load(local);
            }
        };
        var row = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6, 0, 0, 0) };
        buttons.Children.AddRange([open, browse]);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        row.Children.AddRange([buttons, path]);
        _body.Children.Add(row);
        var found = PackageImportSession.Candidates().ToList();
        if (found.Count > 0)
        {
            _body.Children.Add(Note("In Downloads and on the Desktop:"));
            foreach (var file in found)
            {
                var pick = new Button { Content = file, Background = Avalonia.Media.Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
                pick.Click += (_, _) => Load(file);
                _body.Children.Add(pick);
            }
        }
    }

    private void ShowPlan(EditorPackageImportPlan plan)
    {
        var manifest = plan.Manifest;
        _body.Children.Add(new TextBlock { Text = $"{manifest.Name} {manifest.Version}" + (plan.InstalledVersion is { } installed ? $"   (this project has {installed}: it is replaced)" : ""), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        if (manifest.Description is { Length: > 0 } description)
        {
            _body.Children.Add(new TextBlock { Text = description, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }

        if (plan.HasCode)
        {
            _body.Children.Add(new TextBlock { Text = "This package contains C# code. It is compiled into your project and runs in this editor with your rights. Import it only if you trust where it came from.", Foreground = ShellTheme.Warning, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }

        var replaced = plan.Files.Count(f => f.ReplacesOtherFile);
        _body.Children.Add(new TextBlock { Text = $"{plan.Files.Count} files" + (replaced > 0 ? $", {replaced} replace files of yours" : "") + (plan.Removed.Count > 0 ? $", {plan.Removed.Count} old files removed" : "") });
        if (plan.CreatesScriptsProject)
        {
            _body.Children.Add(Note("Creates Scripts/<project>.Scripts.csproj for its code (set as scripts.project)."));
        }

        if (plan.CreatesEditorProject)
        {
            _body.Children.Add(Note("Creates Editor/<project>.Editor.csproj for its editor code (set as scripts.editorProject)."));
        }

        var files = new StackPanel();
        files.Children.AddRange(plan.Files.Select(f => File(f.ReplacesOtherFile ? "replaces  " : "          ", f.Target, f.ReplacesOtherFile ? ShellTheme.Warning : ShellTheme.Text)));
        files.Children.AddRange(plan.Removed.Select(r => File("removes   ", r, ShellTheme.Muted)));
        _body.Children.Add(new Border { BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(1), Height = 260, Child = new ScrollViewer { Content = files } });
    }

    private static TextBlock File(string what, string path, Avalonia.Media.IBrush brush) =>
        new() { Text = what + path, Foreground = brush, FontFamily = ShellTheme.CodeFont, FontSize = 12, Margin = new Thickness(6, 0) };

    private StackPanel Buttons()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (_session.Plan is { } plan)
        {
            var import = new Button { Content = "Import", Width = 110, IsEnabled = plan.CanImport, Classes = { "accent" } };
            import.Click += (_, _) =>
            {
                if (_session.Import())
                {
                    Close();
                }
                else
                {
                    Refresh();
                }
            };
            var back = new Button { Content = "Back", Width = 110 };
            back.Click += (_, _) =>
            {
                _session.Close();
                Refresh();
            };
            row.Children.AddRange([import, back]);
        }

        var cancel = new Button { Content = "Cancel", Width = 110 };
        cancel.Click += (_, _) => Close();
        row.Children.Add(cancel);
        return row;
    }

    private void Load(string? path)
    {
        if ((path ?? "").Trim().Trim('"') is { Length: > 0 } file)
        {
            _session.Load(file);
            Refresh();
        }
    }
}
