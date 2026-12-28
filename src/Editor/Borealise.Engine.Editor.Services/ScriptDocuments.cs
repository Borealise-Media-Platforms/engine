// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text;
using System.Text.RegularExpressions;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scripting.Compiler;
using Borealise.Engine.Scripting.Missions;
using Borealise.Engine.Scripting.Syntax;

namespace Borealise.Engine.Editor.Services;

public enum ScriptKind
{
    /// <summary>.brlss gameplay script: checked live while typing.</summary>
    Mission,

    /// <summary>C# game code: compiled by the script reload controller when saved.</summary>
    CSharp,

    /// <summary>Anything else that is text (JSON assets, shaders, notes).</summary>
    Text,
}

/// <summary>A file open in the script editor (UI-free): text, unsaved changes, and checks.</summary>
public sealed class ScriptDocument
{
    private DateTime _diskTime;

    private ScriptDocument(string path, string text)
    {
        FullPath = path;
        Text = SavedText = text;
        _diskTime = File.GetLastWriteTimeUtc(path);
        Kind = Path.GetExtension(path).ToUpperInvariant() switch
        {
            ".BRLSS" => ScriptKind.Mission,
            ".CS" => ScriptKind.CSharp,
            _ => ScriptKind.Text,
        };
    }

    public string FullPath { get; private set; }

    /// <summary>The file was renamed or moved: it is saved there from now on.</summary>
    public void MovedTo(string fullPath) => FullPath = fullPath;

    public string Name => Path.GetFileName(FullPath);

    public ScriptKind Kind { get; }

    /// <summary>Current (possibly unsaved) text, with '\n' line endings.</summary>
    public string Text { get; set; }

    public string SavedText { get; private set; }

    /// <summary><see cref="Text"/> with the line endings files have here.</summary>
    public string TextForDisk => OperatingSystem.IsWindows() ? Text.Replace("\n", "\r\n", StringComparison.Ordinal) : Text;

    public bool IsDirty => Text != SavedText;

    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ScriptDocument Open(string path) => new(Path.GetFullPath(path), File.ReadAllText(path).ReplaceLineEndings("\n"));

    /// <summary>Writes the text; the editor's watchers then reimport (.brlss) or recompile and hot-reload (.cs).</summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Save()
    {
        EditorFiles.WriteText(FullPath, TextForDisk);
        SavedText = Text;
        _diskTime = File.GetLastWriteTimeUtc(FullPath);
    }

    /// <summary>
    /// Picks up changes made outside the editor. Unsaved edits are never overwritten: returns true (and keeps the edits)
    /// when the file changed underneath them, so the UI can warn.
    /// </summary>
    public bool CheckDisk()
    {
        if (!File.Exists(FullPath) || File.GetLastWriteTimeUtc(FullPath) == _diskTime)
        {
            return false;
        }

        _diskTime = File.GetLastWriteTimeUtc(FullPath);
        var disk = File.ReadAllText(FullPath).ReplaceLineEndings("\n");
        if (disk == SavedText)
        {
            return false;
        }

        if (IsDirty)
        {
            return true;
        }

        Text = SavedText = disk;
        return false;
    }

    /// <summary>Compiles a .brlss text the way the importer does (unknown API functions are warnings). Empty for other kinds.</summary>
    public IReadOnlyList<Diagnostic> Check() => Kind == ScriptKind.Mission
        ? ScriptCompiler.Compile(Text, Name, new CompileOptions { Api = StandardApi.All, AllowUnknownFunctions = true }).Diagnostics
        : [];
}

/// <summary>Starting points for new scripts, so nobody has to remember the boilerplate.</summary>
public static partial class ScriptTemplates
{
    public static bool IsValidName(string name) => Identifier().IsMatch(name ?? "");

    /// <summary>Writes <c>Scripts/&lt;Name&gt;.cs</c> with a component skeleton in the project's namespace.</summary>
    /// <exception cref="ArgumentException">Invalid class name.</exception>
    /// <exception cref="IOException">The file already exists, or the project has no C# scripts project.</exception>
    public static string CreateComponent(GameProject project, string name) => CreateComponent(project, name, null, ["public float Speed = 1f;"]);

    /// <summary>The same for a class scenes already ask for: in the namespace of <paramref name="typeId"/>, with <paramref name="fields"/> for the values they kept.</summary>
    /// <exception cref="ArgumentException">Invalid class name.</exception>
    /// <exception cref="IOException">The file already exists, or the project has no C# scripts project.</exception>
    public static string CreateComponent(GameProject project, string name, string? typeId, IReadOnlyList<string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(project);
        if (!IsValidName(name))
        {
            throw new ArgumentException($"'{name}' is not a valid C# class name.", nameof(name));
        }

        var scripts = project.Scripts?.Project is { Length: > 0 } relative
            ? Path.GetDirectoryName(project.ResolveProjectFile(relative))!
            : throw new IOException("This project has no C# scripts project (\"scripts\" in the project file).");
        var path = Path.Combine(scripts, name + ".cs");
        var own = (GamePackage.IsValidExecutableName(project.Name) ? project.Name : Path.GetFileNameWithoutExtension(project.ProjectFile)).Replace(' ', '_').Replace('-', '_'); // as the templates call it
        var ns = Identifier().IsMatch(own) ? own : "Game";
        if (typeId is not null)
        {
            ns = typeId.LastIndexOf('.') is > 0 and var dot ? typeId[..dot] : ""; // the scene's id is the full name
        }

        var body = string.Concat(fields.Select(f => f.StartsWith('\n') ? f + "\n" : $"    {f}\n"));
        return Write(path, $$"""
            using Borealise.Engine;
            using Borealise.Engine.Mathematics;

            {{(ns.Length > 0 ? $"namespace {ns};" : "")}}

            /// <summary>Describe what {{name}} does.</summary>
            public sealed class {{name}} : Component
            {
                // Public fields are saved with the scene and shown in the Inspector.
            {{body}}
                public override void Start()
                {
                }

                public override void Update()
                {
                }
            }

            """);
    }

    /// <summary>Writes <c>Assets/&lt;folder&gt;/&lt;name&gt;.brlss</c> with a one-objective mission.</summary>
    /// <exception cref="ArgumentException">Invalid name.</exception>
    /// <exception cref="IOException">The file already exists.</exception>
    public static string CreateMission(GameProject project, string name, string folder = "Missions")
    {
        ArgumentNullException.ThrowIfNull(project);
        if (!IsValidName(name))
        {
            throw new ArgumentException($"'{name}' is not a valid mission name (letters, digits, '_').", nameof(name));
        }

        var id = string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
        return Write(project.ResolveAsset(Path.Combine(folder, name + ".brlss")), $$"""
            // Run with a MissionRunner component: Script = this file, Start Mission = "{{id}}".
            mission "{{id}}" {
                name = "{{name}}"

                on start { objective.activate("first") }

                objective "first" {
                    description = "Describe the goal"
                    wait until player.distance_to("Goal") < 1
                    objective.complete()
                    mission.complete()
                }

                on complete { log("{{name}} complete") }
            }

            """);
    }

    private static string Write(string path, string text)
    {
        if (File.Exists(path))
        {
            throw new IOException($"'{path}' already exists.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings(OperatingSystem.IsWindows() ? "\r\n" : "\n"), new UTF8Encoding(false));
        return path;
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,63}$")]
    private static partial Regex Identifier();
}
