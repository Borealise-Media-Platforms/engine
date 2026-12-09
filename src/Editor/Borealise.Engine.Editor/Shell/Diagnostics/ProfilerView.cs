// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Borealise.Engine.Core.Diagnostics;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Diagnostics;

/// <summary>
/// The editor's frame times, as the ImGui Profiler had them: Pause freezes the view, Save writes a report to
/// <c>Library/Profiles</c>, a summary line (average, fps, p95, allocations, collections), the frame graph, then each
/// profiled region (indented by depth) with its average and slowest time and calls over the last second, and the counters.
/// </summary>
internal sealed class ProfilerView : ShellPanel
{
    private const int WindowFrames = 60;
    private readonly EditorApp _editor;
    private readonly ToggleButton _pause = new() { Content = "Pause", FontSize = 12, MinHeight = 24, Padding = new Thickness(8, 2), Focusable = false };
    private readonly TextBlock _summary = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center };
    private readonly FrameGraph _graph = new() { Margin = new Thickness(6, 0) };
    private readonly ItemsControl _rows = new();

    public ProfilerView(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(6, 4) };
        bar.Children.AddRange([_pause, ShellTheme.IconButton(Icons.Save, "Save a profiler report", () => Panels.ProfilerPanel.SaveReport(editor.ShellContext, editor.ShellProfiler), 26), _summary]);
        SetDock(bar, Avalonia.Controls.Dock.Top);
        SetDock(_graph, Avalonia.Controls.Dock.Top);
        var header = Row(new ProfilerRow("Region", "avg ms", "max ms", "calls", Muted: true));
        SetDock(header, Avalonia.Controls.Dock.Top);
        _rows.ItemTemplate = new FuncDataTemplate<ProfilerRow?>((row, _) => row is null ? new Grid() : Row(row));
        Children.AddRange([bar, _graph, header, new ScrollViewer { Content = _rows }]);
    }

    public override string Title => "Profiler";

    public override string Icon => Icons.Activity;

    public override void Show()
    {
        if (_pause.IsChecked == true)
        {
            return; // frozen: the last summary and graph stay
        }

        var profiler = _editor.ShellProfiler;
        var summary = profiler.Summarize(WindowFrames);
        _summary.Text = string.Create(CultureInfo.InvariantCulture, $"{summary.AverageFrameMilliseconds:0.00} ms ({summary.AverageFps:0} fps), p95 {summary.P95FrameMilliseconds:0.00} ms, {summary.AverageAllocatedKilobytes:0.0} KB/frame, GC {summary.Gen0Collections}/{summary.Gen1Collections}/{summary.Gen2Collections}");
        _graph.Show([.. profiler.Frames.Select(f => f.Milliseconds)]);
        _rows.ItemsSource = Rows(summary);
    }

    /// <summary>The table's rows: the regions, indented by depth, then the counters.</summary>
    public static ProfilerRow[] Rows(ProfileSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        static string Ms(double value) => value.ToString("0.000", CultureInfo.InvariantCulture);
        return
        [
            .. summary.Samples.Select(s => new ProfilerRow(new string(' ', s.Depth * 3) + s.Name, Ms(s.AverageMilliseconds), Ms(s.MaxMilliseconds), s.AverageCalls.ToString("0.#", CultureInfo.InvariantCulture))),
            .. summary.AverageCounters.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new ProfilerRow(c.Key, c.Value.ToString("0.#", CultureInfo.InvariantCulture), "", "", Muted: true)),
        ];
    }

    private static Grid Row(ProfilerRow row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,*,*,*"), Margin = new Thickness(8, 1) };
        string[] cells = [row.Region, row.Average, row.Max, row.Calls];
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = new TextBlock { Text = cells[i], FontFamily = ShellTheme.CodeFont, FontSize = 12, Foreground = row.Muted ? ShellTheme.Muted : ShellTheme.Text, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }

        return grid;
    }
}

/// <summary>One line of the Profiler's table; counters and the header are muted.</summary>
internal sealed record ProfilerRow(string Region, string Average, string Max, string Calls, bool Muted = false);
