// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Diagnostics;
using Newtonsoft.Json;
using static Borealise.Engine.Editor.Shell.Dialogs.SettingsRows;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Tools > Diagnostics Settings, as the ImGui window had it: debug UI toggles and keys, HUD appearance, budgets and
/// thresholds, the debug windows and metric providers offered. Edits change this editor session (used from the next
/// Play); "Save to project" writes them into the .mnvtproj so builds use them too.
/// </summary>
internal sealed class DiagnosticsDialog : ShellDialog
{
    private static readonly string[] Themes = ["dark", "light", "classic"];
    private static readonly string[] Panels = ["Profiler", "Console", "Budgets", "Renderer", "ECS", "Memory", "Scripting", "Physics", "Assets", "Mixer"];
    private static readonly string[] Providers = ["Time", "Memory", "Renderer", "Runtime", "Assets"];
    private readonly EditorContext _context;
    private readonly TextBlock _status = Note("");
    private readonly StackPanel _settings = new() { Spacing = 4 };

    public DiagnosticsDialog(EditorContext context)
        : base("Diagnostics", 560)
    {
        _context = context;
        (SizeToContent, Height, CanResize) = (SizeToContent.Manual, 680, true);
        var save = new Button { Content = "Save to project" };
        save.Click += (_, _) => Save(_context.DiagnosticsSettings);
        var revert = new Button { Content = "Revert to project" };
        revert.Click += (_, _) =>
        {
            _context.DiagnosticsSettings = _context.Session.Project.Diagnostics.Clone();
            _status.Text = "Reverted to the project's settings.";
            Fill(); // the editors were bound to the replaced settings
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.AddRange([save, revert]);
        Fill();
        Content = new ScrollViewer { Content = Body(Note("Changes apply from the next Play. Budgets of a running game can be changed in its Budgets window (F6)."), buttons, _status, _settings) };
    }

    /// <summary>Four increasing percentages as thresholds; null while they are not (still typing).</summary>
    public static BudgetThresholds? ParseThresholds(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 100 : double.NaN).ToArray();
        if (values.Length != 4 || values.Any(double.IsNaN))
        {
            return null;
        }

        var thresholds = new BudgetThresholds(values[0], values[1], values[2], values[3]);
        try
        {
            thresholds.Validate();
            return thresholds;
        }
        catch (ArgumentException)
        {
            return null; // not increasing yet
        }
    }

    private void Fill()
    {
        var s = _context.DiagnosticsSettings;
        var (o, keys, t) = (s.Overlay, s.Keys, s.Thresholds);
        _settings.Children.Clear();
        _settings.Children.AddRange([
            Section("Runtime debug interface"),
            Check("Enabled (Play Mode, Player, Debug builds)", s.Enabled, v => s.Enabled = v),
            Check("Include in Release builds", s.IncludeInRelease, v => s.IncludeInRelease = v),
            Check("Show HUD at start", s.ShowOverlayByDefault, v => s.ShowOverlayByDefault = v),
            Check("Profiler", s.EnableProfiler, v => s.EnableProfiler = v),
            Check("GPU timing (timer queries)", s.EnableGpuTiming, v => s.EnableGpuTiming = v),
            Check("Debug drawing", s.EnableDebugDrawing, v => s.EnableDebugDrawing = v),
            Check("Performance warnings", s.EnablePerformanceWarnings, v => s.EnablePerformanceWarnings = v),
            Check("Keyboard shortcuts", s.ShortcutsEnabled, v => s.ShortcutsEnabled = v),
            Number("Max debug draws", s.MaxDebugDrawCommands, 1, 1_000_000, v => s.MaxDebugDrawCommands = (int)v, 1000),
            Number("Warm-up frames", s.WarmupFrames, 0, 100_000, v => s.WarmupFrames = (int)v, 10),
            Number("Warning repeat (s)", s.WarningRepeatSeconds, 0.5, 3600, v => s.WarningRepeatSeconds = v, 0.5),
            Text("Key: HUD", keys.ToggleOverlay, v => keys.ToggleOverlay = v.Trim(), 80),
            Text("Key: Profiler", keys.ToggleProfiler, v => keys.ToggleProfiler = v.Trim(), 80),
            Text("Key: Console", keys.ToggleConsole, v => keys.ToggleConsole = v.Trim(), 80),
            Text("Key: Debug drawing", keys.ToggleDebugDrawing, v => keys.ToggleDebugDrawing = v.Trim(), 80),
            Text("Key: Warnings", keys.ToggleWarnings, v => keys.ToggleWarnings = v.Trim(), 80),
            Text("Key: All windows", keys.ToggleWindows, v => keys.ToggleWindows = v.Trim(), 80),
            Section("HUD"),
            Combo("Corner", Enum.GetNames<OverlayCorner>(), (int)o.Corner, i => o.Corner = (OverlayCorner)i),
            Slider("Opacity", o.Opacity, 0f, 1f, v => o.Opacity = v),
            Slider("Scale", o.Scale, 0.5f, 3f, v => o.Scale = v),
            Combo("Theme", Themes, Math.Max(0, Array.IndexOf(Themes, o.Theme)), i => o.Theme = Themes[i]),
            Text("Title", o.Title, v => o.Title = v),
            Text("Sections", string.Join(", ", o.Sections), v => o.Sections = [.. v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]),
            Note("frame, memory, renderer, runtime, scripting, physics, assets, warnings"),
            Section("Budgets (unchecked = off)"),
            .. typeof(BudgetSettings).GetProperties().Select(p => Budget(s.Budgets, p)),
            Text("Thresholds %", string.Join(" ", new[] { t.Information, t.Warning, t.Error, t.Critical }.Select(v => (v * 100).ToString("0", CultureInfo.InvariantCulture))), v => s.Thresholds = ParseThresholds(v) ?? s.Thresholds),
            Note("information / warning / error / critical, as % of each limit, increasing"),
            Section("Debug windows offered"),
            .. Panels.Select(p => Check(p, !s.DisabledPanels.Contains(p, StringComparer.OrdinalIgnoreCase), on => Toggle(s.DisabledPanels, p, !on))),
            Section("Metric providers"),
            .. Providers.Select(p => Check(p, !s.DisabledProviders.Contains(p, StringComparer.OrdinalIgnoreCase), on => Toggle(s.DisabledProviders, p, !on))),
        ]);
    }

    /// <summary>A budget: its switch (off: null) beside its limit.</summary>
    private static Control Budget(BudgetSettings budgets, System.Reflection.PropertyInfo property)
    {
        var value = (double?)property.GetValue(budgets);
        var number = new NumericUpDown { Value = (decimal)(value ?? 1), Minimum = 0.001m, Maximum = 1_000_000_000m, Width = 150, IsEnabled = value is not null, FormatString = "0.###" };
        number.ValueChanged += (_, e) => property.SetValue(budgets, (double)(e.NewValue ?? 1m));
        var on = Check("", value is not null, v =>
        {
            property.SetValue(budgets, v ? (double)(number.Value ?? 1m) : null);
            number.IsEnabled = v;
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        row.Children.AddRange([on, number]);
        return Labelled(property.Name, row);
    }

    private static void Toggle(List<string> list, string name, bool present)
    {
        list.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (present)
        {
            list.Add(name);
        }
    }

    private void Save(DiagnosticsSettings settings)
    {
        var problems = settings.Validate();
        try
        {
            _context.Session.Project.SaveDiagnostics(settings);
            _status.Text = problems.Count == 0 ? "Saved to the project file." : "Saved; fixed: " + string.Join(" ", problems);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _status.Text = "Could not save: " + ex.Message;
        }
    }
}
