// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>What a component is for, each of its fields, and how a script uses it: from the documentation the editor carries and the project's own files, so it works without the internet.</summary>
internal sealed class HelpDialog : ShellDialog
{
    private readonly EditorApp _editor;
    private readonly ListBox _list = new() { Width = 210 };
    private readonly StackPanel _page = new() { Spacing = 6, Margin = new Thickness(16, 4, 16, 16) };
    private readonly ScrollViewer _scroll;
    private string? _shown;
    private readonly TextBox _search = new() { PlaceholderText = "Search components", FontSize = 12 };

    public HelpDialog(EditorApp editor)
        : base("Component help", 780)
    {
        _editor = editor;
        (SizeToContent, Height, MinWidth, MinHeight, CanResize, WindowStartupLocation) = (SizeToContent.Manual, 560, 520, 320, true, WindowStartupLocation.CenterOwner);
        _scroll = new ScrollViewer { Content = _page, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var left = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(_search, Dock.Top);
        left.Children.AddRange([_search, _list]);
        DockPanel.SetDock(left, Dock.Left);
        Content = new DockPanel { Children = { left, _scroll } };
        _search.TextChanged += (_, _) => Fill(_shown); // comes a moment after the change, also when a page was asked for
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedItem is ListBoxItem { Tag: string name })
            {
                Show(name);
            }
        };
        ShowAsked();
    }

    /// <summary>Goes to the component help was asked about.</summary>
    public void ShowAsked()
    {
        _search.Text = "";
        Fill(_editor.ShellHelpAbout);
    }

    /// <summary>A line or two of C# that use the component; its first field that can be set stands for the others.</summary>
    public static string Example(Type component, IReadOnlyList<InspectableMember> members)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(members);
        var name = char.ToLowerInvariant(component.Name[0]) + component.Name[1..];
        var line = $"var {name} = GetComponent<{component.Name}>();";
        var (member, value) = members.Select(m => (m, m.Type == typeof(bool) ? "true" : m.Type == typeof(float) ? "2f" : m.Type == typeof(int) ? "2" : m.Type == typeof(string) ? "\"Hello\"" : null)).FirstOrDefault(m => m.Item2 is not null);
        return member is null ? line : $"{line}\n{name}.{member.Name} = {value};";
    }

    // By name: a type kept here would keep the scripts of before a reload in memory.
    private IEnumerable<ComponentEntry> Components() => ComponentCatalog.List(_editor.ShellComponentTypes.Select(t => t.Value), Sources);

    private IEnumerable<string> Sources() => ScriptSources.Files(_editor.ShellContext.Session.Project).Select(File.ReadAllText);

    private void Fill(string? choose)
    {
        _list.Items.Clear();
        foreach (var entry in ComponentCatalog.Find([.. Components()], _search.Text))
        {
            _list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = entry.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }, Tag = entry.Type.FullName, Padding = new Thickness(6, 3), MinHeight = 0 });
        }

        var at = _list.Items.OfType<ListBoxItem>().ToList().FindIndex(i => (string?)i.Tag == choose);
        _list.SelectedIndex = at >= 0 ? at : Math.Min(0, _list.ItemCount - 1);
        if (_list.SelectedIndex >= 0)
        {
            _list.ScrollIntoView(_list.SelectedIndex);
        }
    }

    private void Show(string fullName)
    {
        _shown = fullName;
        _page.Children.Clear();
        _scroll.Offset = default;
        if (Components().FirstOrDefault(c => c.Type.FullName == fullName) is not { } entry)
        {
            return;
        }

        var type = entry.Type;
        var own = entry.Group == ComponentCatalog.OwnGroup;
        var about = own ? entry.About : ComponentCatalog.EngineDoc(type.Assembly.GetName().Name!, fullName.Replace('+', '.'));
        Add(entry.Name, 16, bold: true);
        Add(entry.Group, 12, ShellTheme.Muted);
        Add(about.Length > 0 ? about : "Nobody has written about it yet. Put this above its class, and it is shown here and in Add Component:", 13);
        if (about.Length == 0)
        {
            Code("/// <summary>What it is for, in a sentence.</summary>");
        }

        if (Attribute.GetCustomAttribute(type, typeof(HelpUrlAttribute)) is HelpUrlAttribute { Address: { } address })
        {
            var open = new Button { Content = "Open its page on the web", FontSize = 12 };
            ToolTip.SetTip(open, address.ToString());
            open.Click += async (_, _) => await Launcher.LaunchUriAsync(address).ConfigureAwait(true);
            _page.Children.Add(open);
        }

        var members = MemberInspector.GetMembers(type).ToList();
        if (members.Count > 0)
        {
            Add("Fields", 13, bold: true, above: 10);
            foreach (var member in members)
            {
                var words = MemberDocs.Of(member, Sources);
                Add(InspectableMember.Nicify(member.Name), 12, bold: true, above: 2);
                if (words.Length > 0)
                {
                    Add(words, 12, ShellTheme.MutedOnChosen);
                }
            }
        }

        Add("In a script on the same object", 13, bold: true, above: 10);
        Code(Example(type, members));
    }

    private void Add(string text, double size, IBrush? color = null, bool bold = false, double above = 0) => _page.Children.Add(new SelectableTextBlock
    {
        Text = text, FontSize = size, Foreground = color ?? ShellTheme.Text, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Margin = new Thickness(0, above, 0, 0),
    });

    private void Code(string text) => _page.Children.Add(new Border
    {
        Background = ShellTheme.ChromeDark, Padding = new Thickness(10, 6),
        Child = new SelectableTextBlock { Text = text, FontFamily = ShellTheme.CodeFont, FontSize = 12, Foreground = ShellTheme.Text, TextWrapping = TextWrapping.Wrap },
    });
}
