// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>What became of saving the project file.</summary>
public enum ProjectSaved
{
    Saved,

    /// <summary>The values are wrong (<see cref="ProjectSettingsDocument.Problems"/>); nothing was written.</summary>
    Refused,

    /// <summary>Something else wrote the file since it was read; nothing was written over it.</summary>
    ChangedOutside,
}

/// <summary>
/// The project file (<c>.brlsproj</c>) while its settings are edited. Values are read and set by their place in the file
/// ("window.width"); everything the editor does not touch stays in it as it was. Nothing is written before <see cref="Save"/>, and
/// nothing wrong is.
/// </summary>
public sealed class ProjectSettingsDocument
{
    private static readonly JObject Defaults = JObject.FromObject(new GameProject { Profile = ProjectProfile.TwoD }, BrlsJson.CreateSerializer());

    private readonly GameProject _project;
    private readonly HashSet<string> _touched = new(StringComparer.Ordinal);
    private string _onDisk = "";
    private JObject _read = [];
    private JObject _now = [];

    /// <exception cref="IOException">The project file cannot be read.</exception>
    /// <exception cref="JsonException">The project file is no longer valid JSON.</exception>
    public ProjectSettingsDocument(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _project = project;
        Read();
    }

    public string File => _project.ProjectFile;

    public bool IsDirty => !JToken.DeepEquals(_read, _now);

    /// <summary>What saving writes.</summary>
    public string Text => BrlsJson.ToText(_now) + "\n";

    /// <summary>What is wrong with the values as they are now.</summary>
    public IReadOnlyList<SerializationDiagnostic> Problems { get; private set; } = [];

    /// <summary>Whether something else wrote the file since it was read here.</summary>
    /// <exception cref="IOException">The file cannot be read now.</exception>
    public bool ChangedOutside => System.IO.File.ReadAllText(File) != _onDisk;

    /// <summary>The value at a place, or what it is when the file does not say.</summary>
    public T? Get<T>(string path) => Find(_now, path) is { Type: not JTokenType.Null } token ? token.ToObject<T>(BrlsJson.CreateSerializer())
        : Default(path) is { Type: not JTokenType.Null } standard ? standard.ToObject<T>(BrlsJson.CreateSerializer()) : default;

    /// <summary>
    /// Sets the value at a place. A null, and a value that would be the same without saying it, is not written into a file that has no such
    /// member: a project file stays as short as it was.
    /// </summary>
    public void Set(string path, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var token = value is null ? null : JToken.FromObject(value, BrlsJson.CreateSerializer());
        var said = Find(_read, path) is not null;
        Put(_now, path, token is not null && !said && JToken.DeepEquals(token, Default(path)) ? null : token);
        _touched.Add(path);
        Check();
    }

    /// <summary>The build profiles: the file's own, or the standard ones while it has none.</summary>
    public IReadOnlyList<BuildProfile> Profiles => Get<List<BuildProfile>>(ProfilesPath) is { Count: > 0 } own ? own : [.. BuildProfile.Defaults.Select(p => p.Clone())];

    /// <summary>The file has profiles of its own.</summary>
    public bool HasOwnProfiles => Find(_now, ProfilesPath) is JArray { Count: > 0 };

    /// <summary>Changes the profiles; the standard ones become the file's own with it. Members of a profile that are as usual are left out.</summary>
    public void ChangeProfiles(Action<List<BuildProfile>> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var old = Find(_now, ProfilesPath) as JArray;
        var profiles = Profiles.ToList();
        string[] before = [.. profiles.Select(p => p.Name)];
        var same = JArray.FromObject(profiles, BrlsJson.CreateSerializer());
        change(profiles);
        if (JToken.DeepEquals(same, JArray.FromObject(profiles, BrlsJson.CreateSerializer())))
        {
            return; // a list that only showed its value: the standard ones stay unwritten
        }

        var usual = JObject.FromObject(new BuildProfile(), BrlsJson.CreateSerializer());
        Set(ProfilesPath, profiles.Count == 0 ? null : new JArray(profiles.Select(profile =>
        {
            var json = JObject.FromObject(profile, BrlsJson.CreateSerializer());
            var said = Array.IndexOf(before, profile.Name) is var at and >= 0 ? old?.ElementAtOrDefault(at) as JObject : null;
            foreach (var property in json.Properties().ToList())
            {
                if (property.Name is not ("name" or "configuration" or "target") && said?.ContainsKey(property.Name) != true && JToken.DeepEquals(property.Value, usual[property.Name]))
                {
                    property.Remove();
                }
            }

            return json;
        })));
    }

    /// <summary>The collision layers as they are now.</summary>
    public PhysicsSettings Physics => Get<PhysicsSettings>(PhysicsPath) is { } said ? new PhysicsSettings { Layers = said.Layers ?? [], Ignore = said.Ignore ?? [] } : new();

    /// <summary>Names a collision layer; an empty name takes it away. Scenes keep the number, so what is on the layer stays on it.</summary>
    public void NameLayer(int layer, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNotEqual(layer is >= 0 and < PhysicsLayers.Count, true, nameof(layer));
        var names = Physics.Layers;
        while (names.Count <= layer)
        {
            names.Add("");
        }

        names[layer] = name.Trim();
        while (names.Count > 0 && string.IsNullOrEmpty(names[^1]))
        {
            names.RemoveAt(names.Count - 1);
        }

        SetPhysics(names, Physics.Ignore);
    }

    /// <summary>Takes a layer's name away and lets it collide with everything again; no table shows a layer without a name.</summary>
    public void RemoveLayer(int layer)
    {
        NameLayer(layer, "");
        SetPhysics(Physics.Layers, [.. Physics.Ignore.Where(p => !p.Contains(layer))]);
    }

    /// <summary>Whether two layers collide.</summary>
    public void LetCollide(int a, int b, bool collide)
    {
        var pairs = Physics.Ignore.Where(p => !((p[0] == a && p[1] == b) || (p[0] == b && p[1] == a))).ToList();
        if (!collide)
        {
            pairs.Add([Math.Min(a, b), Math.Max(a, b)]);
        }

        SetPhysics(Physics.Layers, [.. pairs.OrderBy(p => p[0]).ThenBy(p => p[1])]);
    }

    private void SetPhysics(List<string> layers, List<int[]> ignore)
    {
        var section = new JObject();
        if (layers.Count > 0)
        {
            section["layers"] = new JArray(layers);
        }

        if (ignore.Count > 0)
        {
            section["ignore"] = new JArray(ignore.Select(p => new JArray(p)));
        }

        Set(PhysicsPath, section.Count > 0 ? section : null); // a project without layers of its own opens in an older engine too
    }

    private const string PhysicsPath = "physics";
    private const string SortingPath = "sorting";

    /// <summary>The layers for drawing as they are now, from the farthest to the nearest, with Default among them.</summary>
    public IReadOnlyList<SortingLayer> SortingLayers => new SortingLayers(Get<SortingSettings>(SortingPath)?.Layers ?? []).All;

    /// <summary>
    /// Changes the layers for drawing. With Default alone, as it always was, the file says nothing of them and an older engine opens the project.
    /// </summary>
    public void ChangeSortingLayers(Action<List<SortingLayer>> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var layers = SortingLayers.ToList();
        change(layers);
        Set(SortingPath, layers is [{ Id: 0, Name: "Default", SortByY: false }] ? null : new JObject
        {
            ["layers"] = new JArray(layers.Select(l =>
            {
                var json = new JObject { ["id"] = l.Id, ["name"] = l.Name };
                if (l.SortByY)
                {
                    json["sortByY"] = true;
                }

                return json;
            })),
        });
    }

    /// <summary>A number no layer has had: a counter would give that of a removed one again, and what is still on that one would be on the new layer.</summary>
    public int NewSortingLayerId()
    {
        int id;
        do
        {
            id = Random.Shared.Next(1000, int.MaxValue);
        }
        while (SortingLayers.Any(l => l.Id == id));
        return id;
    }

    /// <summary>A name no profile has yet.</summary>
    public string FreeProfileName(string name)
    {
        var free = name;
        for (var i = 2; Profiles.Any(p => p.Name.Equals(free, StringComparison.OrdinalIgnoreCase)); i++)
        {
            free = $"{name}-{i}";
        }

        return free;
    }

    /// <summary>Writes the file and takes the settings into the open project.</summary>
    /// <exception cref="IOException">The file cannot be read or written.</exception>
    public ProjectSaved Save()
    {
        if (ChangedOutside)
        {
            return ProjectSaved.ChangedOutside;
        }

        Check();
        if (Problems.Count > 0)
        {
            return ProjectSaved.Refused;
        }

        var text = Text;
        _project.SaveSettings(text);
        (_onDisk, _read) = (text, (JObject)_now.DeepClone());
        _touched.Clear();
        return ProjectSaved.Saved;
    }

    /// <summary>Reads the file again and puts what was changed here on top of it, so neither side is lost.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="JsonException">The file is no longer valid JSON.</exception>
    public void ReadAgain()
    {
        var mine = _touched.Where(path => !JToken.DeepEquals(Find(_read, path), Find(_now, path))).Select(path => (Path: path, Value: Find(_now, path)?.DeepClone())).ToList();
        Read();
        foreach (var (path, value) in mine)
        {
            Put(_now, path, value);
            _touched.Add(path);
        }

        Check();
    }

    /// <summary>Forgets what was changed here.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="JsonException">The file is no longer valid JSON.</exception>
    public void Revert() => Read();

    private const string ProfilesPath = "buildProfiles";

    private void Read()
    {
        var text = System.IO.File.ReadAllText(File);
        using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None }; // a title may look like a date
        var document = JObject.Load(reader);
        (_onDisk, _read, _now) = (text, document, (JObject)document.DeepClone());
        _touched.Clear();
        Check();
    }

    private void Check() => Problems = _project.Check(Text);

    private static JToken? Default(string path) => Find(Defaults, path);

    // The project is read without regard to case, so a member somebody wrote as "Window" is the same one.
    private static JToken? Find(JObject document, string path)
    {
        JToken? at = document;
        foreach (var name in path.Split('.'))
        {
            at = (at as JObject)?.GetValue(name, StringComparison.OrdinalIgnoreCase);
        }

        return at;
    }

    private static void Put(JObject document, string path, JToken? value)
    {
        var names = path.Split('.');
        var (at, made) = (document, new Stack<(JObject In, string Name)>());
        foreach (var name in names[..^1])
        {
            if (at.GetValue(name, StringComparison.OrdinalIgnoreCase) is not JObject inner)
            {
                if (value is null)
                {
                    return;
                }

                at[name] = inner = [];
            }

            made.Push((at, name));
            at = inner;
        }

        var property = at.Property(names[^1], StringComparison.OrdinalIgnoreCase);
        if (value is not null)
        {
            if (property is null)
            {
                at[names[^1]] = value;
            }
            else
            {
                property.Value = value;
            }

            return;
        }

        property?.Remove();
        while (property is not null && at.Count == 0 && made.TryPop(out var parent))
        {
            parent.In.Property(parent.Name, StringComparison.OrdinalIgnoreCase)?.Remove(); // no empty sections
            at = parent.In;
        }
    }
}
