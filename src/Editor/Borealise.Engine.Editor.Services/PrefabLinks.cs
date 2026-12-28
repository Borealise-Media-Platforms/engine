// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Keeps the copies of a prefab in step with it. A copy put in a scene remembers its prefab (<see cref="GameObject.Prefab"/>).
/// <see cref="Apply"/> writes one copy back to the prefab and brings its changes to all others, in the open scene and in the
/// project's other scenes and prefabs; <see cref="Revert"/> makes a copy like the prefab again. What somebody changed on a copy
/// stays: a value follows the prefab only where the copy still had the prefab's old one. It works on the files' JSON, matching
/// objects by name and place and components by type, so components whose scripts do not compile survive it.
/// </summary>
public static class PrefabLinks
{
    /// <summary>The object that is a prefab's copy: <paramref name="gameObject"/> or the nearest one above it.</summary>
    public static GameObject? RootOf(GameObject? gameObject)
    {
        for (var at = gameObject?.Transform; at is not null; at = at.Parent)
        {
            if (!at.GameObject.Prefab.IsNone)
            {
                return at.GameObject;
            }
        }

        return null;
    }

    /// <summary>Saves <paramref name="copy"/> to its prefab and updates every other copy. Returns how many others, and in how many files.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone, or the copy contains another copy of the same prefab.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static (int Copies, int Files) Apply(EditorSession session, GameObject copy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(copy);
        var prefab = copy.Prefab.Guid;
        var path = PathOf(session, prefab);
        if (Below(copy).Any(o => o.Prefab.Guid == prefab))
        {
            throw new InvalidOperationException("This object contains another copy of the same prefab, which would never end. Unlink one of them first.");
        }

        var before = Read(session, prefab, path);
        var after = JObject.Parse(session.Serializer.SerializePrefab(copy));
        var root = (JObject)after["gameObjects"]![0]!;
        root.Remove("prefab");
        root["name"] = before["gameObjects"]![0]!["name"]!.DeepClone(); // "Enemy 3" is what this copy is called
        foreach (var place in new[] { "localPosition", "localRotation" })
        {
            root["transform"]![place] = before["gameObjects"]![0]!["transform"]![place]!.DeepClone(); // where one copy stands is its own matter
        }

        return Write(session, prefab, path, before, after, copy.Id);
    }

    /// <summary>Gives a prefab a new content that came from outside (a map drawn again) and updates every copy of it. Returns how many, and in how many files.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static (int Copies, int Files) Replace(EditorSession session, Guid prefab, string json)
    {
        ArgumentNullException.ThrowIfNull(session);
        var path = PathOf(session, prefab);
        return Write(session, prefab, path, Read(session, prefab, path), JObject.Parse(json), null);
    }

    private static (int Copies, int Files) Write(EditorSession session, Guid prefab, string path, JObject before, JObject after, Guid? but)
    {
        // The other files first: they are read while the prefab still is what their copies were made from.
        var changed = new Dictionary<string, string>();
        var copies = 0;
        foreach (var user in session.Assets.GetDependents(prefab).Where(a => a.Type is AssetTypes.Scene or AssetTypes.Prefab && a.Path != session.ScenePath && a.Guid != prefab))
        {
            var document = JObject.Parse(File.ReadAllText(session.Assets.FullPath(user.Guid)));
            if (document["gameObjects"] is JArray && Update(document, prefab, before, after, null) is var updated and > 0)
            {
                changed[user.Path] = document.ToString();
                copies += updated;
            }
        }

        session.History.Commit();
        var scene = JObject.Parse(session.Capture());
        var here = Update(scene, prefab, before, after, but);
        changed[path] = after.ToString();
        var old = changed.Keys.ToDictionary(p => p, p => File.ReadAllText(AssetPaths.Resolve(session.Assets.AssetsDirectory, p)));
        session.Assets.WriteFiles(changed.ToDictionary(c => c.Key, c => Encoding.UTF8.GetBytes(c.Value)));
        if (here > 0)
        {
            session.Rewrite(scene.ToString(), "Apply Prefab");
        }

        session.History.CommitWith("Apply Prefab", () => PutBack(session, changed, old), () => PutBack(session, old, changed));

        return (copies + here, changed.Count - 1); // the prefab itself is no other file
    }

    /// <summary>Undo and redo: the files get their other text, except those something else has changed or taken away since.</summary>
    private static void PutBack(EditorSession session, Dictionary<string, string> from, Dictionary<string, string> to)
    {
        var files = new Dictionary<string, byte[]>();
        foreach (var (path, text) in to)
        {
            var full = AssetPaths.Resolve(session.Assets.AssetsDirectory, path);
            if (File.Exists(full) && File.ReadAllText(full) == from[path])
            {
                files[path] = Encoding.UTF8.GetBytes(text);
            }
        }

        session.Assets.WriteFiles(files);
    }

    /// <summary>Makes <paramref name="copy"/> like its prefab again; its name and place stay. One undo step.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static void Revert(EditorSession session, GameObject copy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(copy);
        var prefab = Read(session, copy.Prefab.Guid, PathOf(session, copy.Prefab.Guid));
        var scene = JObject.Parse(session.Capture());
        var items = (JArray)scene["gameObjects"]!;
        var mine = Tree(items, copy.Id.ToString());
        Replace(items, mine, new Merge(mine, Tree(prefab)).Run(mine)); // against itself nothing counts as changed
        session.Rewrite(scene.ToString(), "Revert to Prefab");
    }

    private static string PathOf(EditorSession session, Guid prefab) =>
        session.Assets.Get(prefab)?.Path ?? throw new InvalidOperationException("The prefab of this object no longer exists.");

    private static IEnumerable<GameObject> Below(GameObject gameObject) =>
        gameObject.Transform.Children.SelectMany(c => Below(c.GameObject).Prepend(c.GameObject));

    /// <summary>The prefab as the serializer writes it today: a file written by hand leaves defaults out.</summary>
    private static JObject Read(EditorSession session, Guid prefab, string path)
    {
        var loaded = session.Serializer.Deserialize(File.ReadAllText(session.Assets.FullPath(prefab)), path).Scene;
        return loaded.RootObjects is [var root] ? JObject.Parse(session.Serializer.SerializePrefab(root)) : throw new InvalidOperationException($"'{path}' must have exactly one root object.");
    }

    private static int Update(JObject document, Guid prefab, JObject before, JObject after, Guid? except)
    {
        var items = (JArray)document["gameObjects"]!;
        var link = new AssetRef(prefab).ToString();
        var ids = items.OfType<JObject>().Where(o => o.Value<string>("prefab") == link && o.Value<string>("id") != except?.ToString()).Select(IdOf).ToList();
        foreach (var id in ids)
        {
            var mine = Tree(items, id);
            Replace(items, mine, new Merge(Tree(before), Tree(after)).Run(mine));
        }

        return ids.Count;
    }

    private static string IdOf(JObject o) => o.Value<string>("id") ?? "";

    private static Node Tree(JObject prefab) => Tree((JArray)prefab["gameObjects"]!, IdOf((JObject)prefab["gameObjects"]![0]!));

    private static Node Tree(JArray items, string root)
    {
        var children = items.OfType<JObject>().ToLookup(o => o.Value<string>("parent") ?? "");
        Node Of(JObject o) => new(o, [.. children[IdOf(o)].Select(Of)]);
        return Of(items.OfType<JObject>().First(o => IdOf(o) == root));
    }

    private static void Replace(JArray items, Node old, Node now)
    {
        var at = items.IndexOf(old.Json);
        foreach (var one in old.All().ToList())
        {
            one.Json.Remove();
        }

        foreach (var one in now.All())
        {
            items.Insert(Math.Min(at++, items.Count), one.Json);
        }
    }

    private sealed record Node(JObject Json, List<Node> Children)
    {
        public IEnumerable<Node> All() => Children.SelectMany(c => c.All()).Prepend(this);
    }

    /// <summary>One copy, the prefab it was made from and the prefab as it is now.</summary>
    private sealed class Merge(Node before, Node after)
    {
        private readonly Dictionary<string, string> _old = []; // ids of the prefab before, and now, as the copy has them
        private readonly Dictionary<string, string> _new = [];

        public Node Run(Node mine)
        {
            Match(before, mine, _old);
            Match(after, mine, _new);
            var merged = Merged(before, after, mine, root: true);
            return merged;
        }

        private static IEnumerable<((string, int) Key, T Item)> Keyed<T>(IEnumerable<T> items, Func<T, string> name) =>
            items.GroupBy(name).SelectMany(g => g.Select((item, i) => ((g.Key, i), item)));

        private static Dictionary<(string, int), Node> Children(Node? node) =>
            Keyed(node?.Children ?? [], c => c.Json.Value<string>("name") ?? "").ToDictionary(c => c.Key, c => c.Item);

        private static Dictionary<(string, int), JObject> Components(Node? node) =>
            Keyed((node?.Json["components"] as JArray ?? []).OfType<JObject>(), c => c.Value<string>("type") ?? "").ToDictionary(c => c.Key, c => c.Item);

        private static void Match(Node prefab, Node? mine, Dictionary<string, string> ids)
        {
            ids[IdOf(prefab.Json)] = mine is null ? Guid.NewGuid().ToString() : IdOf(mine.Json);
            var components = Components(mine);
            foreach (var (key, component) in Components(prefab))
            {
                ids[IdOf(component)] = components.TryGetValue(key, out var same) ? IdOf(same) : Guid.NewGuid().ToString();
            }

            var children = Children(mine);
            foreach (var (key, child) in Children(prefab))
            {
                Match(child, children.GetValueOrDefault(key), ids);
            }
        }

        private Node Merged(Node? old, Node now, Node mine, bool root = false)
        {
            var json = (JObject)mine.Json.DeepClone();
            json["active"] = Pick(old?.Json["active"], now.Json["active"], json["active"]);
            if (Pick(old?.Json["group"] ?? false, now.Json["group"] ?? false, json["group"] ?? false)?.Value<bool>() == true)
            {
                json["group"] = true;
            }
            else
            {
                json.Remove("group");
            }

            if (!root)
            {
                json["name"] = Pick(old?.Json["name"], now.Json["name"], json["name"]);
            }

            foreach (var part in root ? ["localScale"] : new[] { "localPosition", "localRotation", "localScale" })
            {
                json["transform"]![part] = Pick(old?.Json["transform"]?[part], now.Json["transform"]?[part], json["transform"]![part]);
            }

            var (olds, theirs, own) = (Components(old), Components(now), Components(mine));
            var components = new JArray();
            foreach (var (key, component) in theirs)
            {
                if (own.TryGetValue(key, out var same))
                {
                    var was = olds.GetValueOrDefault(key);
                    var merged = (JObject)same.DeepClone();
                    merged["enabled"] = Pick(was?["enabled"], component["enabled"], merged["enabled"]);
                    var data = merged["data"] as JObject ?? [];
                    foreach (var value in (component["data"] as JObject ?? []).Properties())
                    {
                        data[value.Name] = Pick(was?["data"]?[value.Name], value.Value, data[value.Name]);
                    }

                    merged["data"] = data;
                    components.Add(merged);
                }
                else if (!olds.ContainsKey(key)) // else somebody took it off this copy
                {
                    components.Add(Mapped(component, _new));
                }
            }

            foreach (var component in own.Where(c => !theirs.ContainsKey(c.Key) && !olds.ContainsKey(c.Key)))
            {
                components.Add(component.Value.DeepClone()); // this copy's own addition
            }

            json["components"] = components;
            var (oldChildren, theirChildren, ownChildren) = (Children(old), Children(now), Children(mine));
            var children = new List<Node>();
            foreach (var (key, child) in theirChildren)
            {
                if (ownChildren.TryGetValue(key, out var same))
                {
                    children.Add(Merged(oldChildren.GetValueOrDefault(key), child, same));
                }
                else if (!oldChildren.ContainsKey(key))
                {
                    children.Add(Added(child));
                }
            }

            children.AddRange(ownChildren.Where(c => !theirChildren.ContainsKey(c.Key) && !oldChildren.ContainsKey(c.Key)).Select(c => Kept(c.Value)));
            return new Node(json, children);
        }

        private Node Added(Node node) => new((JObject)Mapped(node.Json, _new), [.. node.Children.Select(Added)]);

        private static Node Kept(Node node) => new((JObject)node.Json.DeepClone(), [.. node.Children.Select(Kept)]);

        /// <summary>The prefab's value now, unless this copy's is not the one the prefab had: then it is an own one and stays.</summary>
        private JToken? Pick(JToken? old, JToken? now, JToken? mine) =>
            now is not null && (mine is null || old is null || Same(Mapped(old, _old), mine)) ? Mapped(now, _new) : mine?.DeepClone();

        private static JToken Mapped(JToken token, Dictionary<string, string> ids)
        {
            var copy = token.DeepClone();
            foreach (var value in (copy as JContainer)?.DescendantsAndSelf().OfType<JValue>().ToList() ?? [])
            {
                if (value.Value is string id && ids.TryGetValue(id, out var mine))
                {
                    value.Value = mine;
                }
            }

            return copy is JValue { Value: string only } && ids.TryGetValue(only, out var one) ? new JValue(one) : copy;
        }

        private static bool Same(JToken a, JToken b) => (a, b) switch
        {
            (JObject x, JObject y) => x.Count == y.Count && x.Properties().All(p => y[p.Name] is { } other && Same(p.Value, other)),
            (JArray x, JArray y) => x.Count == y.Count && x.Zip(y).All(p => Same(p.First, p.Second)),
            _ when a.Type is JTokenType.Integer or JTokenType.Float && b.Type is JTokenType.Integer or JTokenType.Float => Math.Abs(a.Value<double>() - b.Value<double>()) < 1e-5,
            _ => JToken.DeepEquals(a, b),
        };
    }
}
