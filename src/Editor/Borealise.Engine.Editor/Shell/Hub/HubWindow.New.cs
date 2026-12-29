// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Build;
using Borealise.Engine.Editor.Shell.Dialogs;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Hub;

/// <summary>Making a project from a template, and the question for the profile of an old one.</summary>
internal sealed partial class HubWindow
{
    /// <summary>Where new projects go: the user's documents, or the home folder where a system has no such place (Linux without XDG folders).</summary>
    internal static string DefaultLocation()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(documents.Length > 0 && Directory.Exists(documents) ? documents : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Borealise.Engine Projects");
    }

    private StackPanel NewSection()
    {
        var section = new StackPanel { Spacing = 8, Children = { Heading("New project") } };
        string engine;
        IReadOnlyList<ProjectTemplate> templates;
        try
        {
            engine = EngineLocation.FindRoot();
            templates = ProjectTemplates.List(EngineLocation.TemplatesDirectory(engine));
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or InvalidDataException)
        {
            section.Children.Add(ShellDialog.Note($"Templates unavailable: {ex.Message}"));
            return section;
        }

        var name = new TextBox { Text = "My Game", MaxLength = 64 };
        var location = new TextBox { Text = DefaultLocation() };
        var browse = new Button { Content = "Browse..." };
        browse.Click += async (_, _) => location.Text = await PickFolder("Where the project's folder goes", location.Text).ConfigureAwait(true) ?? location.Text;
        var template = new ListBox { ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() => new WrapPanel()), Padding = new Thickness(0) };
        ScrollViewer.SetHorizontalScrollBarVisibility(template, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled); // the tiles go on in the next row
        var about = ShellDialog.Note("");
        var target = ShellDialog.Note("");
        void Describe()
        {
            about.Text = (template.SelectedItem as ListBoxItem)?.Tag is ProjectTemplate chosen ? chosen.Description : "";
            target.Text = $"Makes {Path.Combine(Clean(location.Text), GamePackage.ExecutableNameFor(name.Text ?? ""))}";
        }

        void Fill(ProjectProfile profile)
        {
            template.Items.Clear();
            foreach (var t in templates.Where(t => t.Profile == profile))
            {
                template.Items.Add(new ListBoxItem { Content = Tile(t), Tag = t, Width = 108, Height = 76, Padding = new Thickness(4), CornerRadius = new CornerRadius(4), IsSelected = t.Id == ProjectTemplates.DefaultTemplateId(profile) });
            }

            template.SelectedIndex = Math.Max(template.SelectedIndex, 0);
            Describe();
        }

        var profiles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
        foreach (var profile in ProjectProfiles.All)
        {
            var choice = new RadioButton { Content = profile.DisplayName(), GroupName = "profile", IsChecked = profile == ProjectProfile.TwoD };
            choice.IsCheckedChanged += (_, _) =>
            {
                if (choice.IsChecked == true)
                {
                    Fill(profile);
                }
            };
            profiles.Children.Add(choice);
        }

        var create = new Button { Content = "Create", Background = ShellTheme.AccentSoft };
        create.Click += (_, _) => Create((template.SelectedItem as ListBoxItem)?.Tag as ProjectTemplate, (name.Text ?? "").Trim(), Clean(location.Text), engine);
        section.Children.AddRange([Label("Name"), name, Label("Location"), Row(location, browse), profiles, template, about, target, create]);
        Fill(ProjectProfile.TwoD);
        name.TextChanged += (_, _) => Describe();
        location.TextChanged += (_, _) => Describe();
        template.SelectionChanged += (_, _) => Describe();
        return section;
    }

    private static StackPanel Tile(ProjectTemplate template)
    {
        var icon = template.Id switch
        {
            "basic-2d" => Icons.Gamepad2,
            "blocks-2d" => Icons.Puzzle,
            "tasks-app" => Icons.ListChecks,
            _ when template.Name.Contains("Empty", StringComparison.OrdinalIgnoreCase) => Icons.File,
            _ when template.Id.Contains("platformer", StringComparison.Ordinal) => Icons.Layers,
            _ when template.Id.Contains("rpg", StringComparison.Ordinal) => Icons.Map,
            _ when template.Id.Contains("island", StringComparison.Ordinal) => Icons.Mountain,
            _ => template.Profile == ProjectProfile.App ? Icons.AppWindow : template.Profile == ProjectProfile.TwoD ? Icons.Gamepad2 : Icons.Box,
        };
        return new StackPanel
        {
            Spacing = 6, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont, FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = template.Name.Split(" (")[0], FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
            },
        };
    }

    private static TextBlock Label(string text) => new() { Text = text, Foreground = ShellTheme.Muted, FontSize = 12 };

    private void Create(ProjectTemplate? template, string name, string location, string engine)
    {
        if (template is null)
        {
            return;
        }

        if (!Path.IsPathFullyQualified(location))
        {
            Fail($"\"{location}\" is no full path: start it at the disk's root, or use Browse.");
            return;
        }

        try
        {
            Choose(ProjectTemplates.Create(template, name, Path.Combine(location, GamePackage.ExecutableNameFor(name)), engine));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or SerializationException or InvalidDataException)
        {
            Fail(ex.Message);
        }
    }

    private void AskProfile(GameProject project, ProfileInference conflict)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var profile in ProjectProfiles.All.Where(p => p != ProjectProfile.App))
        {
            var make = new Button { Content = $"Make it {profile.DisplayName()}" };
            make.Click += (_, _) => Migrate(project, profile);
            buttons.Children.Add(make);
        }

        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => ShowStart();
        buttons.Children.Add(cancel);
        var file = Path.GetFileName(project.ProjectFile);
        TextBlock Words(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
        _body.Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 12,
                MaxWidth = 720,
                Margin = new Thickness(28, 8),
                HorizontalAlignment = HorizontalAlignment.Left,
                Children =
                {
                    Heading($"Choose the profile of {project.Name}"),
                    Words("This project was made before projects had a profile, and its scenes contain both 2D and 3D components. A project is either 2D or 3D, and the profile decides which engine modules it is built with; it cannot be guessed here."),
                    Words(conflict.Describe()),
                    ShellDialog.Note($"The profile is saved in {file}; the current file is kept as {file}.v1.bak. Components of the other profile stay in the scenes and are reported when the project is validated."),
                    buttons,
                },
            },
        };
    }

    private void Migrate(GameProject project, ProjectProfile choice)
    {
        try
        {
            ProjectProfileMigration.Migrate(project, choice);
            SelectedProject = project.ProjectFile;
            Close();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            Fail(ex.Message);
        }
    }
}
