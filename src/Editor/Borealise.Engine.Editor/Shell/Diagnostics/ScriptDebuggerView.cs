// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Diagnostics;

/// <summary>
/// The state of <c>.mnvts</c> scripts in Play Mode, as the ImGui Script Debugger had it: where execution stopped, with
/// Continue (F5) and Step (F10), its call stack and locals, and each mission runner's globals, missions and coroutines.
/// A new stop brings the tab to the front. The lists are rebuilt only when their text changes, keeping what is open.
/// </summary>
internal sealed class ScriptDebuggerView : ShellPanel
{
    private static readonly IBrush StopBrush = new SolidColorBrush(Color.FromRgb(255, 204, 77));
    private readonly EditorApp _editor;
    private readonly TextBlock _status = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _stopButtons = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly StackPanel _sections = new() { Margin = new Thickness(6, 0, 6, 6), Spacing = 2 };
    private readonly Dictionary<string, bool> _open = [];
    private ScriptBreak? _shown;
    private string _signature = "";

    public ScriptDebuggerView(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        _stopButtons.Children.AddRange([
            ShellTheme.IconButton(Icons.Play, "Continue (F5)", () => Debugger.Continue(), 26),
            ShellTheme.IconButton(Icons.StepForward, "Step (F10)", () => Debugger.Step(), 26),
        ]);
        var bar = new DockPanel { Margin = new Thickness(6, 4) };
        SetDock(_stopButtons, Avalonia.Controls.Dock.Left);
        _stopButtons.Margin = new Thickness(0, 0, 8, 0);
        bar.Children.AddRange([_stopButtons, _status]);
        SetDock(bar, Avalonia.Controls.Dock.Top);
        Children.AddRange([bar, new ScrollViewer { Content = _sections }]);
    }

    public override string Title => "Script Debugger";

    public override string Icon => Icons.Bug;

    private ScriptDebugSession Debugger => _editor.ShellContext.ScriptDebugger;

    /// <summary>True once for each new stop, so the dock shows this tab.</summary>
    public override bool WantsFront()
    {
        var stop = Debugger.Break;
        var wants = stop is not null && !ReferenceEquals(stop, _shown);
        _shown = stop;
        return wants;
    }

    public override void Show()
    {
        var context = _editor.ShellContext;
        var stop = Debugger.Break;
        var playing = context.PlayMode.IsPlaying;
        _status.Text = DebuggerReport.Status(stop, playing, PathOf);
        _status.Foreground = stop is null ? ShellTheme.Muted : StopBrush;
        _stopButtons.IsVisible = stop is not null;
        var runners = context.PlayMode.PlayScene?.FindObjectsOfType<MissionRunner>() ?? [];
        var breakpoints = Debugger.Breakpoints.OrderBy(b => b.Line).Select(b => $"{context.Session.Assets.Get(b.Script)?.Path ?? b.Script.ToString()}:{b.Line}");
        var sections = DebuggerReport.Sections(stop, playing, breakpoints, runners, PathOf);
        var signature = string.Join('\n', sections.Select(s => s.Title + "\n" + string.Join('\n', s.Lines)));
        if (signature != _signature)
        {
            _signature = signature;
            Rebuild(sections);
        }
    }

    /// <summary>Scripts compile with their asset reference as source name; show the asset path instead.</summary>
    private string PathOf(string source) =>
        AssetRef.TryParse(source, out var asset) && _editor.ShellContext.Session.Assets.Get(asset.Guid) is { } record ? record.Path : source;

    private void Rebuild(List<DebuggerSection> sections)
    {
        _sections.Children.Clear();
        foreach (var section in sections)
        {
            var lines = new StackPanel { Margin = new Thickness(12, 0, 0, 4) };
            foreach (var line in section.Lines)
            {
                lines.Children.Add(new SelectableTextBlock { Text = line, FontFamily = ShellTheme.CodeFont, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            }

            var expander = new Expander
            {
                Header = new TextBlock { Text = section.Title, FontSize = 12, FontWeight = FontWeight.SemiBold },
                Content = lines,
                IsExpanded = _open.GetValueOrDefault(section.Key, true),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0),
                MinHeight = 0,
            };
            var key = section.Key;
            expander.Expanded += (_, _) => _open[key] = true;
            expander.Collapsed += (_, _) => _open[key] = false;
            _sections.Children.Add(expander);
        }
    }
}
