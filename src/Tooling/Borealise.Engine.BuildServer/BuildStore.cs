// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// The builds, each in its folder under <c>&lt;workspace&gt;/builds/&lt;id&gt;</c>: <c>build.json</c>, <c>log.txt</c> and
/// the packages. Builds that were running or queued when the server stopped are marked interrupted when it starts.
/// Only the newest <see cref="BuildServerOptions.KeepBuilds"/> are kept.
/// </summary>
public sealed class BuildStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly Lock _lock = new();
    private readonly Dictionary<string, BuildJob> _jobs = new(StringComparer.Ordinal);
    private readonly int _keep;

    public BuildStore(string workspace, int keep)
    {
        Root = Path.GetFullPath(Path.Combine(workspace, "builds"));
        _keep = Math.Max(1, keep);
        Directory.CreateDirectory(Root);
        foreach (var file in Directory.EnumerateFiles(Root, "build.json", SearchOption.AllDirectories))
        {
            if (JsonSerializer.Deserialize<BuildJob>(File.ReadAllText(file), Json) is { Id.Length: > 0 } job)
            {
                if (job.State is BuildState.Queued or BuildState.Running)
                {
                    job.State = BuildState.Interrupted;
                    Write(job);
                }

                _jobs[job.Id] = job;
            }
        }
    }

    /// <summary>The folder holding every build's folder.</summary>
    public string Root { get; }

    /// <summary>The builds, newest first.</summary>
    public IReadOnlyList<BuildJob> All()
    {
        lock (_lock)
        {
            return [.. _jobs.Values.OrderByDescending(j => j.Id, StringComparer.Ordinal)];
        }
    }

    public BuildJob? Find(string id)
    {
        lock (_lock)
        {
            return _jobs.GetValueOrDefault(id);
        }
    }

    /// <summary>The build's folder; ids are checked, so a request cannot name another path.</summary>
    public string Folder(string id) =>
        id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? Path.Combine(Root, id) : throw new ArgumentException("Not a build id.", nameof(id));

    /// <summary>Adds a queued build; queued builds of the same branch it replaces are superseded.</summary>
    public void Add(BuildJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        lock (_lock)
        {
            foreach (var older in _jobs.Values.Where(j => j.State == BuildState.Queued && j.Ref == job.Ref && !j.IsTag))
            {
                older.State = BuildState.Superseded;
                Write(older);
            }

            _jobs[job.Id] = job;
            Write(job);
            foreach (var old in _jobs.Values.OrderByDescending(j => j.Id, StringComparer.Ordinal).Skip(_keep)
                         .Where(j => j.State is not (BuildState.Queued or BuildState.Running)).ToList())
            {
                _jobs.Remove(old.Id);
                Directory.Delete(Folder(old.Id), recursive: true);
            }
        }
    }

    /// <summary>Saves a build's changed state.</summary>
    public void Save(BuildJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        lock (_lock)
        {
            Write(job);
        }
    }

    private void Write(BuildJob job)
    {
        var folder = Folder(job.Id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "build.json"), JsonSerializer.Serialize(job, Json));
    }
}
