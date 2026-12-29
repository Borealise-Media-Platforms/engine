// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Newtonsoft.Json;

namespace Borealise.Engine.Editor.Services;

/// <summary>Where the editor's window stood.</summary>
public sealed class WindowPlace
{
    public int X { get; set; }

    public int Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    public bool Maximized { get; set; }

    /// <summary>The least the main window can be made.</summary>
    public const double LeastWidth = 900, LeastHeight = 480;

    /// <summary>Where a window opens that was never here before: maximized when it is larger than the screen (its working area in pixels).</summary>
    public static WindowPlace First(double width, double height, (int Width, int Height, double Scaling) screen)
    {
        const double Title = 32; // above the size, which is only the window's inside
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        var (across, down) = (screen.Width / scaling, screen.Height / scaling);
        return width <= across && height + Title <= down
            ? new WindowPlace { Width = width, Height = height }
            : new WindowPlace { Width = Math.Min(width, Math.Max(LeastWidth, across * 0.9)), Height = Math.Min(height, Math.Max(LeastHeight, down * 0.85)), Maximized = true };
    }

    /// <summary>
    /// The place on the screens there are now, each its area in pixels: null when the top of the window would be on none of them. A window larger than its screen
    /// is made to fit.
    /// </summary>
    /// <param name="scaling">Pixels of that screen to a unit of the window's size.</param>
    public WindowPlace? On(IEnumerable<(int X, int Y, int Width, int Height, double Scaling)> screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        foreach (var screen in screens)
        {
            // A piece of the title bar has to be there to take the window by.
            if (X + 80 < screen.X || X + 80 > screen.X + screen.Width || Y + 10 < screen.Y || Y + 10 > screen.Y + screen.Height)
            {
                continue;
            }

            var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
            return new WindowPlace { X = X, Y = Y, Width = Math.Clamp(Width, LeastWidth, Math.Max(LeastWidth, screen.Width / scaling)), Height = Math.Clamp(Height, LeastHeight, Math.Max(LeastHeight, screen.Height / scaling)), Maximized = Maximized };
        }

        return null;
    }
}

/// <summary>How a scene was looked at: 2D uses X, Y and Zoom, 3D the point the camera turns about and from where.</summary>
public sealed class SceneCamera
{
    public float X { get; set; }

    public float Y { get; set; }

    public float Z { get; set; }

    public float Zoom { get; set; } = 1f;

    public float Distance { get; set; } = 12f;

    public float Yaw { get; set; }

    public float Pitch { get; set; }

    public bool Orthographic { get; set; }

    [JsonIgnore]
    public bool IsSane => new[] { X, Y, Z, Zoom, Distance, Yaw, Pitch }.All(float.IsFinite) && Zoom > 0f && Distance > 0f;
}

/// <summary>A file open in one of the editor's tabs.</summary>
/// <param name="File">Relative to the project's folder.</param>
/// <param name="Line">The cursor's line, where the tab has one.</param>
public sealed record OpenFile(string File, int Line = 0);

/// <summary>
/// How the editor was left in a project, to be there again the next time: in <c>Library/Editor/workspace.json</c>, for one user on
/// one computer. Nothing here is needed: a file that is gone, a screen that is not connected or a damaged file is left out.
/// </summary>
public sealed class WorkspaceMemory
{
    private const int MostScenes = 50;

    private string? _written;

    /// <summary>The scene that was open, relative to Assets.</summary>
    public string? Scene { get; set; }

    public WindowPlace? Window { get; set; }

    /// <summary>Widths and heights the user chose; null: as the window has room.</summary>
    public double? LeftWidth { get; set; }

    public double? RightWidth { get; set; }

    public double? BottomHeight { get; set; }

    /// <summary>The user folded the panel to its tabs.</summary>
    public bool LeftFolded { get; set; }

    public bool BottomFolded { get; set; }

    /// <summary>Tools that have a tab in the middle because the user chose them, not because a file is open in them.</summary>
    public List<string> Tabs { get; set; } = [];

    /// <summary>The tab in front on the left, in the middle and below, by its title.</summary>
    public string? LeftTab { get; set; }

    public string? CenterTab { get; set; }

    public string? BottomTab { get; set; }

    /// <summary>Tools that were open in windows of their own.</summary>
    public List<string> Windows { get; set; } = [];

    /// <summary>The files open in each tool, by its title; the one in front is the last.</summary>
    public Dictionary<string, List<OpenFile>> Files { get; set; } = [];

    /// <summary>By the scene's path in Assets, the one looked at last at the end.</summary>
    public OrderedDictionary<string, SceneCamera> Cameras { get; set; } = [];

    /// <summary>The Game view's screen, by its name (<see cref="GameScreen"/>), and the user's own size.</summary>
    public string? GameScreen { get; set; }

    public int GameWidth { get; set; } = 800;

    public int GameHeight { get; set; } = 600;

    public static string FileOf(string projectRoot) => Path.Combine(projectRoot, "Library", "Editor", "workspace.json");

    /// <summary>What was written, or an empty memory when there is none or it cannot be read.</summary>
    public static WorkspaceMemory Load(string projectRoot)
    {
        WorkspaceMemory? memory = null;
        try
        {
            var file = FileOf(projectRoot);
            memory = File.Exists(file) ? JsonConvert.DeserializeObject<WorkspaceMemory>(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // The next save replaces it.
        }

        (memory ??= new WorkspaceMemory()).KeepSane();
        return memory;
    }

    /// <summary>Writes it down when something changed since the last time.</summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Save(string projectRoot)
    {
        var text = JsonConvert.SerializeObject(this, Formatting.Indented);
        if (text == _written)
        {
            return;
        }

        var file = FileOf(projectRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        EditorFiles.WriteText(file, text);
        _written = text;
    }

    public SceneCamera? CameraOf(string scene) => Cameras.GetValueOrDefault(scene);

    public void Remember(string scene, SceneCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (!camera.IsSane)
        {
            return;
        }

        Cameras.Remove(scene);
        Cameras[scene] = camera;
        while (Cameras.Count > MostScenes)
        {
            Cameras.RemoveAt(0);
        }
    }

    /// <summary>The files a tool had open that are still there, as full paths.</summary>
    public IReadOnlyList<OpenFile> FilesOf(string tool, string projectRoot) =>
        [.. Files.GetValueOrDefault(tool, []).Select(f => f with { File = Path.GetFullPath(Path.Combine(projectRoot, f.File)) }).Where(f => File.Exists(f.File))];

    /// <summary>The Game view's screen; the free one when nothing is chosen, or a screen that is not offered any more.</summary>
    public GameScreen ChosenScreen() =>
        GameScreen == Services.GameScreen.Own(1, 1).Name
            ? Services.GameScreen.Own(GameWidth, GameHeight)
            : Services.GameScreen.All.FirstOrDefault(s => s.Name == GameScreen) ?? Services.GameScreen.Free;

    private void KeepSane()
    {
        (Windows ??= []).RemoveAll(w => w is null);
        (Tabs ??= []).RemoveAll(t => t is null);
        Files = (Files ?? []).Where(f => f.Value is not null).ToDictionary(f => f.Key, f => f.Value.Where(o => o is { File.Length: > 0 }).ToList());
        Cameras = new OrderedDictionary<string, SceneCamera>((Cameras ?? []).Where(c => c.Value is { IsSane: true }));
        (LeftWidth, RightWidth, BottomHeight) = (Sane(LeftWidth), Sane(RightWidth), Sane(BottomHeight));
        if (Window is { } window && (Sane(window.Width) is null || Sane(window.Height) is null))
        {
            Window = null;
        }

        static double? Sane(double? size) => size is { } s && double.IsFinite(s) && s > 0 ? s : null;
    }
}
