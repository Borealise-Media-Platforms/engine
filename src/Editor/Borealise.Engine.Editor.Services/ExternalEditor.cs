// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using System.Globalization;
using Newtonsoft.Json;

namespace Borealise.Engine.Editor.Services;

public enum ExternalEditorKind
{
    /// <summary>Whatever Windows opens the file type with.</summary>
    SystemDefault,

    /// <summary>VS Code with the project folder open, at the file and line.</summary>
    VisualStudioCode,

    /// <summary>Any program, with an argument template (<see cref="EditorPreferences.CustomEditorArguments"/>).</summary>
    Custom,
}

/// <summary>What happens to a running game when its scripts were compiled again.</summary>
public enum ReloadInPlay
{
    /// <summary>It goes on with the new code, from where it is.</summary>
    GoOn,

    /// <summary>It begins again, from the scene as it is in the editor.</summary>
    StartOver,

    /// <summary>It goes on with the old code; the new one comes at Stop.</summary>
    WaitForStop,
}

/// <summary>Where a tool of the editor opens.</summary>
public sealed class ToolPlace
{
    /// <summary>In a window of its own instead of a tab.</summary>
    public bool OwnWindow { get; set; }

    /// <summary>Where that window stood last, in pixels of the screen.</summary>
    public int? X { get; set; }

    public int? Y { get; set; }

    public double Width { get; set; } = 1100;

    public double Height { get; set; } = 720;
}

/// <summary>How the scene view is worked with; the editor remembers what its bar was set to.</summary>
public sealed class ScenePreferences
{
    /// <summary>How far a notch of the wheel zooms, 1 as it comes.</summary>
    public float ZoomSpeed { get; set; } = 1f;

    /// <summary>Turning the wheel towards you zooms in.</summary>
    public bool InvertWheel { get; set; }

    /// <summary>Dragging holds to the edges and middles of other objects (2D).</summary>
    public bool SnapToObjects { get; set; } = true;

    public float MoveStep { get; set; } = 0.5f;

    public float RotateStep { get; set; } = 15f;

    public float ScaleStep { get; set; } = 0.1f;

    public bool ShowGizmos { get; set; } = true;

    /// <summary>The ground grid (3D).</summary>
    public bool ShowGrid { get; set; } = true;

    public float FlySpeed { get; set; } = 1f;

    /// <summary>What the wheel says, after the user's speed and direction.</summary>
    public float Wheel(float notches) => notches * ZoomSpeed * (InvertWheel ? -1f : 1f);

    internal void KeepSane()
    {
        ZoomSpeed = Within(ZoomSpeed, 0.1f, 5f);
        MoveStep = Within(MoveStep, 0.01f, 100f);
        RotateStep = Within(RotateStep, 1f, 180f);
        ScaleStep = Within(ScaleStep, 0.01f, 10f);
        FlySpeed = Within(FlySpeed, 0.1f, 10f);
    }

    private static float Within(float value, float least, float most) => float.IsFinite(value) ? Math.Clamp(value, least, most) : 1f;
}

/// <summary>How the Script Editor shows and writes code.</summary>
public sealed class CodePreferences
{
    public int FontSize { get; set; } = 13;

    public int TabSize { get; set; } = 4;

    /// <summary>Tab writes a tab character instead of spaces.</summary>
    public bool KeepTabs { get; set; }

    public bool LineNumbers { get; set; } = true;

    public bool WrapLines { get; set; }

    public bool HighlightLine { get; set; }

    internal void KeepSane() => (FontSize, TabSize) = (Math.Clamp(FontSize, 8, 40), Math.Clamp(TabSize, 1, 16));
}

/// <summary>What the Console shows.</summary>
public sealed class ConsolePreferences
{
    public bool Info { get; set; } = true;

    public bool Warnings { get; set; } = true;

    public bool Errors { get; set; } = true;

    /// <summary>A message that repeats stays on one line, with a count.</summary>
    public bool Collapse { get; set; } = true;
}

/// <summary>How the Project panel shows files.</summary>
public sealed class FilesPreferences
{
    /// <summary>The side of a tile; below <see cref="TileLayout.SmallestTile"/> the files are a list.</summary>
    public double TileSize { get; set; } = 72;

    internal void KeepSane() => TileSize = double.IsFinite(TileSize) ? Math.Clamp(TileSize, TileLayout.Least, TileLayout.Most) : 72;
}

/// <summary>The editor's settings that belong to the user, not to a project (stored in %AppData%\Borealise.Engine).</summary>
public sealed class EditorPreferences
{
    public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Borealise.Engine", "editor-preferences.json");

    public ExternalEditorKind ExternalEditor { get; set; } = ExternalEditorKind.SystemDefault;

    /// <summary>VS Code's Code.exe when it was not found automatically.</summary>
    public string VisualStudioCodePath { get; set; } = "";

    public string CustomEditorPath { get; set; } = "";

    /// <summary>Arguments of a custom editor: <c>{file}</c>, <c>{line}</c>, <c>{column}</c> and <c>{project}</c> are replaced (quote them yourself).</summary>
    public string CustomEditorArguments { get; set; } = "\"{file}\"";

    /// <summary>Double-clicking a script (C#, .brlss) opens it in the external editor instead of the Script Editor.</summary>
    public bool OpenScriptsExternally { get; set; }

    /// <summary>Most pictures a second while the editor is in front; 0: as many as the screen shows.</summary>
    public int FrameRate { get; set; }

    /// <summary>The same while another program is in front and no game plays; 0: no fewer than in front.</summary>
    public int BackgroundFrameRate { get; set; } = 15;

    /// <summary>Steps Ctrl+Z goes back in a scene.</summary>
    public int UndoSteps { get; set; } = 100;

    /// <summary>How often unsaved work is copied, in seconds.</summary>
    public int RecoverySeconds { get; set; } = 60;

    public bool ClearConsoleOnPlay { get; set; }

    /// <summary>An error in the log while the game plays pauses it.</summary>
    public bool PauseOnError { get; set; }

    /// <summary>The game waits while another program is in front.</summary>
    public bool PauseInBackground { get; set; }

    /// <summary>C# is compiled as soon as a file is saved; off: at Play and when asked to.</summary>
    public bool CompileOnSave { get; set; } = true;

    public ReloadInPlay ReloadInPlay { get; set; }

    public ScenePreferences Scene { get; set; } = new();

    public CodePreferences Code { get; set; } = new();

    public ConsolePreferences Console { get; set; } = new();

    /// <summary>The game is not heard while it plays in the editor.</summary>
    public bool MuteGame { get; set; }

    public FilesPreferences Files { get; set; } = new();

    /// <summary>Most pictures a second now, 0 without a limit.</summary>
    public int FramesNow(bool inFront, bool playing) =>
        inFront || playing || BackgroundFrameRate == 0 ? FrameRate : FrameRate == 0 ? BackgroundFrameRate : Math.Min(FrameRate, BackgroundFrameRate);

    /// <summary>Where the tools open that were ever given a window, by the title of their tab.</summary>
    public Dictionary<string, ToolPlace> Tools { get; set; } = [];

    /// <summary>The place of a tool; a tab when nothing else was chosen.</summary>
    public ToolPlace Tool(string title)
    {
        Tools ??= [];
        if (!Tools.TryGetValue(title, out var place) || place is null)
        {
            Tools[title] = place = new ToolPlace();
        }

        return place;
    }

    /// <summary>The saved preferences, or defaults when there are none or the file is unreadable.</summary>
    public static EditorPreferences Load(string file)
    {
        try
        {
            var preferences = File.Exists(file) ? JsonConvert.DeserializeObject<EditorPreferences>(File.ReadAllText(file)) ?? new EditorPreferences() : new EditorPreferences();
            preferences.KeepSane();
            return preferences;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new EditorPreferences(); // a damaged file is replaced by the next save
        }
    }

    /// <summary>A file somebody edited by hand must not leave the editor at a picture a minute.</summary>
    private void KeepSane()
    {
        FrameRate = FrameRate <= 0 ? 0 : Math.Clamp(FrameRate, 15, 1000);
        BackgroundFrameRate = BackgroundFrameRate <= 0 ? 0 : Math.Clamp(BackgroundFrameRate, 5, 1000);
        ReloadInPlay = Enum.IsDefined(ReloadInPlay) ? ReloadInPlay : ReloadInPlay.GoOn;
        UndoSteps = Math.Clamp(UndoSteps, 10, 1000);
        RecoverySeconds = Math.Clamp(RecoverySeconds, 10, 3600);
        (Scene ??= new()).KeepSane();
        (Code ??= new()).KeepSane();
        Console ??= new();
        (Files ??= new()).KeepSane();
    }

    /// <exception cref="IOException">The file could not be written.</exception>
    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonConvert.SerializeObject(this, Formatting.Indented));
    }
}

/// <summary>Opens files in the editor the user chose (<see cref="EditorPreferences"/>).</summary>
public static class ExternalEditor
{
    /// <summary>
    /// VS Code's executable: the user's install, the machine-wide one, or one on PATH; null when there is none. On Linux,
    /// <c>code</c> on PATH (packages, snap and flatpak exports all put it there) or the packages' usual install.
    /// </summary>
    public static string? FindVisualStudioCode()
    {
        var windows = OperatingSystem.IsWindows();
        var candidates = windows
            ? new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "Code.exe"),
            }
            : [];

        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Windows: PATH holds VS Code's "bin" folder (code.cmd); Code.exe is one level up.
            if (windows && File.Exists(Path.Combine(folder, "code.cmd")) && Directory.GetParent(folder) is { } parent)
            {
                candidates.Add(Path.Combine(parent.FullName, "Code.exe"));
            }
            else if (!windows)
            {
                candidates.Add(Path.Combine(folder, "code"));
            }
        }

        if (!windows)
        {
            candidates.AddRange(["/usr/share/code/bin/code", "/snap/bin/code", "/var/lib/flatpak/exports/bin/com.visualstudio.code"]);
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>How to open <paramref name="file"/> at a line (1-based) with the preferences' editor.</summary>
    /// <exception cref="InvalidOperationException">The chosen editor is not installed or not configured.</exception>
    public static ProcessStartInfo Command(EditorPreferences preferences, string file, int line, int column, string projectRoot, Func<string?>? findVisualStudioCode = null)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        (line, column) = (Math.Max(1, line), Math.Max(1, column));
        switch (preferences.ExternalEditor)
        {
            case ExternalEditorKind.VisualStudioCode:
                var code = preferences.VisualStudioCodePath is { Length: > 0 } configured ? configured : (findVisualStudioCode ?? FindVisualStudioCode)();
                if (code is null || !File.Exists(code))
                {
                    throw new InvalidOperationException("Visual Studio Code was not found. Install it, or set its executable in Edit > Preferences.");
                }

                var start = new ProcessStartInfo(code) { UseShellExecute = false };
                start.ArgumentList.Add(projectRoot); // the project as the workspace: C# projects get IntelliSense
                start.ArgumentList.Add("--goto");
                start.ArgumentList.Add(string.Create(CultureInfo.InvariantCulture, $"{file}:{line}:{column}"));
                return start;
            case ExternalEditorKind.Custom:
                if (preferences.CustomEditorPath is not { Length: > 0 } path)
                {
                    throw new InvalidOperationException("No custom editor is set: choose its program in Edit > Preferences.");
                }

                var arguments = preferences.CustomEditorArguments
                    .Replace("{file}", file, StringComparison.Ordinal)
                    .Replace("{line}", line.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("{column}", column.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("{project}", projectRoot, StringComparison.Ordinal);
                return new ProcessStartInfo(path, arguments) { UseShellExecute = false };
            default:
                return new ProcessStartInfo(file) { UseShellExecute = true };
        }
    }

    /// <summary>Opens the file; null on success, otherwise why it failed.</summary>
    public static string? Open(EditorPreferences preferences, string file, int line, int column, string projectRoot)
    {
        try
        {
            Process.Start(Command(preferences, file, line, column, projectRoot))?.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            return ex.Message;
        }
    }
}
