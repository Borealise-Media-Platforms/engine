// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Hub;

/// <summary>
/// The first window of the editor: recent projects, a new one, or one from a folder, which may be typed, pasted, picked or
/// dropped on the window. A project from before profiles whose scenes mix 2D and 3D is asked for its profile here.
/// Sets <see cref="SelectedProject"/> and closes.
/// </summary>
internal sealed partial class HubWindow : Window
{
    private readonly RecentProjects _recent;
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap, MinHeight = 20 }; // its place is kept: what somebody is about to press must not move
    private readonly ContentControl _body = new();

    public HubWindow(RecentProjects recent, string? open, (double Seconds, string? Screenshot)? closeAfter)
    {
        _recent = recent;
        (Title, Width, Height, MinWidth, MinHeight) = ("Borealise.Engine", 1000, 660, 760, 520);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = ShellTheme.Chrome;
        Icon = new Avalonia.Controls.WindowIcon(Picture(Graphics.Svg.EngineLogo.Icon(128)));
        Content = Frame();
        ShowStart();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath() is { } dropped)
            {
                OpenPath(dropped);
            }
        });
        if (open is not null)
        {
            Choose(open);
        }

        if (closeAfter is { } after)
        {
            Avalonia.Threading.DispatcherTimer.RunOnce(() => Finish(after.Screenshot), TimeSpan.FromSeconds(after.Seconds));
        }
    }

    /// <summary>The project file chosen by the user, or null if the hub was closed.</summary>
    public string? SelectedProject { get; private set; }

    /// <summary>A loadable project from before profiles whose scenes mix 2D and 3D: only the user can choose its profile.</summary>
    public static bool NeedsProfileChoice(string path)
    {
        try
        {
            var project = GameProject.Load(path);
            return project.NeedsProfileMigration && ProjectProfileMigration.Infer(project).IsConflict;
        }
        catch (Exception ex) when (ex is SerializationException or IOException)
        {
            return false; // the editor's own load reports it
        }
    }

    private static WriteableBitmap Picture(Graphics.Image image)
    {
        var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), Avalonia.Platform.PixelFormat.Rgba8888, Avalonia.Platform.AlphaFormat.Unpremul);
        using var target = bitmap.Lock();
        for (var y = 0; y < image.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(image.Pixels, y * image.Width * 4, target.Address + (y * target.RowBytes), image.Width * 4);
        }

        return bitmap;
    }

    private DockPanel Frame()
    {
        var logo = new Image { Source = Picture(Graphics.Svg.EngineLogo.Render(520)), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var top = new StackPanel { Spacing = 4, Margin = new Thickness(28, 24, 28, 12), Children = { logo, _error } };
        var foot = new TextBlock { Text = $"{EngineCredits.Line}. {EngineCredits.Origin}.   {EngineVersion.Version}", Foreground = ShellTheme.Muted, FontSize = 12, Margin = new Thickness(28, 10, 28, 14), TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        return new DockPanel { Children = { top, foot, _body } };
    }

    private void ShowStart()
    {
        var right = new ScrollViewer { Content = new StackPanel { Spacing = 22, Margin = new Thickness(24, 4, 28, 8), Children = { NewSection(), OpenSection() } } };
        if (_recent.Load().Count == 0)
        {
            _body.Content = right; // the first start: nothing to go back to
            return;
        }

        var left = Recents();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1,*") };
        var line = new Border { Background = ShellTheme.Line };
        Grid.SetColumn(line, 1);
        Grid.SetColumn(right, 2);
        grid.Children.AddRange([left, line, right]);
        _body.Content = grid;
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 16, FontWeight = FontWeight.SemiBold };

    private DockPanel Recents()
    {
        var list = new ListBox { Background = Brushes.Transparent, Margin = new Thickness(12, 0) };
        var projects = _recent.Load();
        foreach (var project in projects)
        {
            var folder = Path.GetDirectoryName(project)!;
            var item = new ListBoxItem
            {
                Tag = project,
                Content = new StackPanel
                {
                    Margin = new Thickness(4, 3),
                    Children =
                    {
                        new TextBlock { Text = Path.GetFileNameWithoutExtension(project), FontSize = 15 },
                        new TextBlock { Text = folder, Foreground = ShellTheme.Muted, FontSize = 12, TextTrimming = TextTrimming.PrefixCharacterEllipsis },
                    },
                },
                ContextMenu = new ContextMenu
                {
                    ItemsSource = new[]
                    {
                        Entry("Open", () => Choose(project)),
                        Entry("Copy path", () => _ = Clipboard?.SetTextAsync(folder)),
                        Entry(OperatingSystem.IsWindows() ? "Show in Explorer" : "Show in file manager", () => Fail(FileManager.Show(folder))),
                        Entry("Remove from this list", () =>
                        {
                            _recent.Remove(project);
                            ShowStart();
                        }),
                    },
                },
            };
            ToolTip.SetTip(item, project);
            list.Items.Add(item);
        }

        list.DoubleTapped += (_, _) => ChooseSelected(list);
        list.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                ChooseSelected(list);
            }
        };
        var heading = Heading("Recent projects");
        heading.Margin = new Thickness(28, 4, 16, 8);
        DockPanel.SetDock(heading, Dock.Top);
        return new DockPanel
        {
            Children = { heading, projects.Count > 0 ? list : new TextBlock { Text = "None yet. Open a folder or make a new project.", Foreground = ShellTheme.Muted, Margin = new Thickness(28, 4), TextWrapping = TextWrapping.Wrap } },
        };
    }

    private static MenuItem Entry(string text, Action run)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => run();
        return item;
    }

    private void ChooseSelected(ListBox list)
    {
        if (list.SelectedItem is ListBoxItem { Tag: string project })
        {
            Choose(project);
        }
    }

    private StackPanel OpenSection()
    {
        var path = new TextBox { PlaceholderText = "Folder or .brlsproj: paste it, or drop it on this window" };
        path.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                OpenPath(path.Text);
            }
        };
        var open = new Button { Content = "Open" };
        open.Click += (_, _) => OpenPath(path.Text);
        var browse = new Button { Content = "Browse..." };
        browse.Click += async (_, _) =>
        {
            if (await PickFolder("Open a project's folder", path.Text).ConfigureAwait(true) is { } folder)
            {
                path.Text = folder;
                OpenPath(folder);
            }
        };
        return new StackPanel { Spacing = 8, Children = { Heading("Open a project"), Row(path, open, browse) } };
    }

    /// <summary>A text field with its buttons on the right.</summary>
    private static DockPanel Row(TextBox text, params Button[] buttons)
    {
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6, 0, 0, 0) };
        right.Children.AddRange(buttons);
        DockPanel.SetDock(right, Dock.Right);
        return new DockPanel { Children = { right, text } };
    }

    private async Task<string?> PickFolder(string title, string? near)
    {
        var folder = Clean(near) is { Length: > 0 } typed && Directory.Exists(typed) ? typed : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var start = await StorageProvider.TryGetFolderFromPathAsync(folder).ConfigureAwait(true);
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, SuggestedStartLocation = start }).ConfigureAwait(true);
        return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
    }

    /// <summary>A path as people have it: quoted, with ~ or spaces around it, or as a file:// address from a file manager.</summary>
    internal static string Clean(string? typed)
    {
        var path = (typed ?? "").Trim().Trim('"', '\'').Trim();
        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var address))
        {
            path = address.LocalPath;
        }

        return path == "~" || path.StartsWith("~/", StringComparison.Ordinal) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..] : path;
    }

    private void OpenPath(string? typed)
    {
        if (Clean(typed) is not { Length: > 0 } path)
        {
            return;
        }

        try
        {
            Choose(GameProject.FindProjectFile(path));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            Fail(ex.Message);
        }
    }

    private void Choose(string projectFile)
    {
        try
        {
            var project = GameProject.Load(projectFile); // validate before closing the hub
            if (project.NeedsProfileMigration && ProjectProfileMigration.Infer(project) is { IsConflict: true } conflict)
            {
                AskProfile(project, conflict);
                return;
            }

            // The editor saves the profile of an unambiguous pre-profile project when it opens it.
            SelectedProject = project.ProjectFile;
            Close();
        }
        catch (Exception ex) when (ex is SerializationException or IOException)
        {
            Fail(ex.Message);
        }
    }

    private void Fail(string? error) => _error.Text = error;

    private void Finish(string? screenshot)
    {
        if (screenshot is not null)
        {
            using var picture = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            picture.Render(this);
            picture.Save(screenshot, new PngBitmapEncoderOptions());
        }

        Close();
    }
}
