// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

public enum PrefabChangeKind
{
    /// <summary>A field, the name, the size, a switch.</summary>
    Value,

    ObjectAdded,
    ObjectRemoved,

    /// <summary>It is in another object than in the prefab.</summary>
    ObjectMoved,

    ComponentAdded,
    ComponentRemoved,
}

/// <summary>One thing in which a copy is not like its prefab.</summary>
/// <param name="Object">The object in the copy; for a removed one, the object it was in.</param>
/// <param name="ObjectName">Its name; of a removed one, the name it has in the prefab.</param>
/// <param name="Component">The component in the copy, if the change is on one that is there.</param>
/// <param name="ComponentType">Its type, also when it was removed.</param>
/// <param name="Member">Of a value: its key in the file ("sortingOrder"), or "enabled", "active", "name", "group", "localScale"...</param>
/// <param name="Part">Which of the prefab's objects or components it is about, or for an added one the object it is in.</param>
/// <param name="PointsOutside">The prefab cannot take it: it points at what is not in the prefab.</param>
public sealed record PrefabChange(PrefabChangeKind Kind, Guid Object, string ObjectName, Guid? Component, string? ComponentType, string? Member, string Part, JToken? InPrefab, JToken? Here, bool PointsOutside)
{
    /// <summary>It is the same thing that changed, whatever its value is by now.</summary>
    public bool IsSame(PrefabChange other) => other is not null && (Kind, Object, Component, Member, Part) == (other.Kind, other.Object, other.Component, other.Member, other.Part);
}

public static partial class PrefabLinks
{
    /// <summary>A copy beside its prefab: which part is which, and how one's ids are said in the other.</summary>
    private sealed class Pairing
    {
        public Pairing(EditorSession session, GameObject copy, JArray items)
        {
            Prefab = copy.Prefab.Guid;
            Path = PathOf(session, Prefab);
            Document = Read(session, Prefab, Path);
            LeaveOutside(Document, copy);
            (Theirs, Mine) = (Tree(Document), Tree(items, copy.Id.ToString()));
            ToPrefab = Pair(Prefab.ToString(), Mine, Theirs);
            ToCopy = ToPrefab.ToDictionary(p => p.Value, p => p.Key);
            Own = Mine.All().DistinctBy(n => IdOf(n.Json)).ToDictionary(n => IdOf(n.Json));
            InPrefab = Theirs.All().DistinctBy(n => IdOf(n.Json)).ToDictionary(n => IdOf(n.Json));
            _theirIds = [.. Theirs.All().SelectMany(Owners).Select(IdOf)];
            var inside = Mine.All().SelectMany(Owners).Select(IdOf).ToHashSet();
            _loose = [.. copy.Scene.GameObjects.SelectMany(o => o.Components.Select(c => c.Id).Append(o.Id)).Select(id => id.ToString()).Concat(inside).Where(id => !ToPrefab.ContainsKey(id))];
        }

        private readonly HashSet<string> _theirIds;
        private readonly HashSet<string> _loose;

        public Guid Prefab { get; }

        public string Path { get; }

        public JObject Document { get; }

        public Node Theirs { get; }

        public Node Mine { get; }

        /// <summary>The prefab's ids by the copy's, and the other way round.</summary>
        public Dictionary<string, string> ToPrefab { get; }

        public Dictionary<string, string> ToCopy { get; }

        public Dictionary<string, Node> Own { get; }

        public Dictionary<string, Node> InPrefab { get; }

        /// <summary>It points at the scene, or at something the prefab does not have.</summary>
        public bool PointsOutside(JToken value) => Strings(value).Any(v => _loose.Contains((string)v.Value!));

        /// <summary>The prefab's value as this copy says it; what the copy does not have is nothing.</summary>
        public JToken? ForCopy(JToken? value) => Said(value, ToCopy, id => _theirIds.Contains(id));

        /// <summary>The copy's value as the prefab says it.</summary>
        public JToken? ForPrefab(JToken? value) => Said(value, ToPrefab, _loose.Contains);

        private static JToken? Said(JToken? value, Dictionary<string, string> ids, Func<string, bool> gone)
        {
            if (value is null)
            {
                return null;
            }

            var holder = new JArray(value.DeepClone());
            foreach (var one in Strings(holder).ToList())
            {
                var id = (string)one.Value!;
                one.Value = ids.TryGetValue(id, out var there) ? there : gone(id) ? null : id;
            }

            return holder[0];
        }

        private static IEnumerable<JValue> Strings(JToken value) =>
            (value is JContainer container ? container.DescendantsAndSelf() : [value]).OfType<JValue>().Where(v => v.Value is string);
    }

    private static readonly string[] OwnParts = ["localPosition", "localRotation"]; // of a copy's root: where one copy stands is its own matter

    /// <summary>The values of an object itself, by the keys <see cref="PrefabChange.Member"/> has for them.</summary>
    private static IEnumerable<(string Key, JToken Value)> ValuesOf(JObject item, bool root)
    {
        if (!root)
        {
            yield return ("name", item["name"] ?? "");
        }

        yield return ("active", item["active"] ?? true);
        yield return ("group", item["group"] ?? false);
        foreach (var part in (item["transform"] as JObject ?? []).Properties().Where(p => !root || !OwnParts.Contains(p.Name)))
        {
            yield return (part.Name, part.Value);
        }
    }

    private static IEnumerable<(string Key, JToken Value)> ValuesOf(JObject component) =>
        (component["data"] as JObject ?? []).Properties().Select(p => (p.Name, p.Value)).Prepend(("enabled", component["enabled"] ?? true));

    private static void Put(JObject item, JObject? component, string key, JToken? value)
    {
        value ??= JValue.CreateNull();
        if (component is not null)
        {
            if (key == "enabled")
            {
                component[key] = value;
            }
            else
            {
                (component["data"] as JObject ?? throw new InvalidOperationException("This component has no values."))[key] = value;
            }
        }
        else if (key == "group" && !value.Value<bool>())
        {
            item.Remove(key);
        }
        else
        {
            (key is "name" or "active" or "group" ? item : item["transform"]!)[key] = value;
        }
    }

    /// <summary>
    /// What is different on <paramref name="copy"/> than in its prefab. Its own name, place and turn are not: each copy has those. A
    /// component whose script is missing is left out.
    /// </summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static IReadOnlyList<PrefabChange> Changes(EditorSession session, GameObject copy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(copy);
        var pairing = new Pairing(session, copy, (JArray)BrlsJson.Parse(session.Serializer.SerializePrefab(copy))["gameObjects"]!);
        var missing = Below(copy).Prepend(copy).SelectMany(o => o.Components).OfType<MissingComponent>().Select(c => c.Id.ToString()).ToHashSet();
        var changes = new List<PrefabChange>();
        foreach (var own in pairing.Mine.All())
        {
            var (id, name) = (IdOf(own.Json), own.Json.Value<string>("name") ?? "");
            var above = own.Json.Value<string>("parent") is { } parent ? pairing.ToPrefab.GetValueOrDefault(parent) : null;
            PrefabChange Change(PrefabChangeKind kind, string part, JObject? component = null, string? member = null, JToken? there = null, JToken? here = null, bool outside = false, bool removed = false) =>
                new(kind, Guid.Parse(id), name, component is null || removed ? null : Guid.Parse(IdOf(component)), component?.Value<string>("type"), member, part, there, here, outside);

            if (!pairing.ToPrefab.TryGetValue(id, out var part))
            {
                if (above is not null) // else it came with the added object it is in
                {
                    changes.Add(Change(PrefabChangeKind.ObjectAdded, above));
                }

                continue;
            }

            var theirs = pairing.InPrefab[part];
            var root = ReferenceEquals(own, pairing.Mine);
            if (!root && theirs.Json.Value<string>("parent") != above)
            {
                changes.Add(Change(PrefabChangeKind.ObjectMoved, part, outside: above is null));
            }

            Compare(ValuesOf(theirs.Json, root), ValuesOf(own.Json, root), part, null);
            var components = Components(theirs).ToDictionary(IdOf);
            foreach (var component in Components(own))
            {
                if (!pairing.ToPrefab.TryGetValue(IdOf(component), out var same))
                {
                    changes.Add(Change(PrefabChangeKind.ComponentAdded, part, component));
                }
                else if (components.Remove(same, out var there) && !missing.Contains(IdOf(component)))
                {
                    Compare(ValuesOf(there), ValuesOf(component), same, component);
                }
            }

            changes.AddRange(components.Values.Where(c => !pairing.ToCopy.ContainsKey(IdOf(c))).Select(c => Change(PrefabChangeKind.ComponentRemoved, IdOf(c), c, removed: true)));
            changes.AddRange(theirs.Children.Where(c => !pairing.ToCopy.ContainsKey(IdOf(c.Json))).Select(c => Change(PrefabChangeKind.ObjectRemoved, IdOf(c.Json)) with { ObjectName = c.Json.Value<string>("name") ?? "" }));

            void Compare(IEnumerable<(string Key, JToken Value)> there, IEnumerable<(string Key, JToken Value)> here, string of, JObject? component)
            {
                var mine = here.ToDictionary(v => v.Key, v => v.Value);
                foreach (var (key, value) in there)
                {
                    if (mine.TryGetValue(key, out var now) && !Same(pairing.ForCopy(value)!, now))
                    {
                        changes.Add(Change(PrefabChangeKind.Value, of, component, key, value, now, pairing.PointsOutside(now)));
                    }
                }
            }
        }

        return changes;
    }

    /// <summary>Makes only these things like the prefab again, on one or more copies. One undo step.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone, or something cannot be put back where it was.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static void Revert(EditorSession session, IReadOnlyList<(Guid Copy, PrefabChange Change)> changes)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(changes);
        var scene = BrlsJson.Parse(session.Capture());
        var items = (JArray)scene["gameObjects"]!;
        foreach (var (id, change) in changes)
        {
            var copy = session.Scene.FindById(id) ?? throw new InvalidOperationException("This copy is no longer in the scene.");
            RevertOne(items, new Pairing(session, copy, items), change);
            InOrder(items, id.ToString());
        }

        session.Rewrite(BrlsJson.ToText(scene), "Revert to Prefab");
    }

    private static void RevertOne(JArray items, Pairing pairing, PrefabChange change)
    {
        switch (change.Kind)
        {
            case PrefabChangeKind.Value:
                var (their, own) = (Find(pairing.InPrefab, change.Part), Find(pairing.Own, pairing.ToCopy.GetValueOrDefault(change.Part, "")));
                var value = (their.Component is { } component ? ValuesOf(component) : ValuesOf(their.Item, root: false)).First(v => v.Key == change.Member).Value;
                Put(own.Item, own.Component, change.Member!, pairing.ForCopy(value));
                break;

            case PrefabChangeKind.ObjectAdded:
                foreach (var one in Find(pairing.Own, change.Object).All().ToList())
                {
                    one.Json.Remove();
                }

                break;

            case PrefabChangeKind.ObjectMoved:
                Move(Find(pairing.Own, change.Object), pairing.ToCopy.GetValueOrDefault(pairing.InPrefab[change.Part].Json.Value<string>("parent") ?? ""));
                break;

            case PrefabChangeKind.ObjectRemoved:
                BringBack(items, pairing, change.Part);
                break;

            case PrefabChangeKind.ComponentAdded:
                Find(pairing.Own, change.Component?.ToString() ?? "").Component?.Remove();
                break;

            case PrefabChangeKind.ComponentRemoved:
                var removed = Find(pairing.InPrefab, change.Part);
                var there = (JArray)removed.Item["components"]!;
                var at = there.IndexOf(removed.Component!);
                var fresh = (JObject)pairing.ForCopy(removed.Component)!;
                fresh["id"] = Guid.NewGuid().ToString();
                Known(fresh, removed.Component!, pairing.Prefab);
                var here = (JArray)Find(pairing.Own, change.Object).Json["components"]!;
                here.Insert(Math.Min(at, here.Count), fresh);
                break;
        }
    }

    private static void BringBack(JArray items, Pairing pairing, string part)
    {
        var top = pairing.InPrefab[part];
        List<Node> gone = [];
        void Take(Node node)
        {
            if (!pairing.ToCopy.ContainsKey(IdOf(node.Json))) // else it was put elsewhere in the copy, and stays there
            {
                gone.Add(node);
                node.Children.ForEach(Take);
            }
        }

        Take(top);
        foreach (var owner in gone.SelectMany(Owners))
        {
            pairing.ToCopy[IdOf(owner)] = Guid.NewGuid().ToString();
        }

        // Before the one it stands before in the prefab, if that is still beside it.
        var parent = top.Json.Value<string>("parent") ?? "";
        var next = pairing.InPrefab[parent].Children.SkipWhile(c => c != top).Skip(1)
            .Select(c => pairing.ToCopy.TryGetValue(IdOf(c.Json), out var id) && pairing.Own.TryGetValue(id, out var own) && own.Json.Value<string>("parent") == pairing.ToCopy[parent] ? own.Json : null).FirstOrDefault(o => o is not null);
        var at = next is null ? items.Count : items.IndexOf(next);
        foreach (var node in gone)
        {
            var made = (JObject)pairing.ForCopy(node.Json)!;
            foreach (var (one, source) in Owners(made).Zip(Owners(node)))
            {
                Known(one, source, pairing.Prefab);
            }

            items.Insert(at++, made);
        }
    }

    /// <summary>A part made from the prefab's: it knows what the prefab's part knew, and which one that is.</summary>
    private static void Known(JObject made, JObject source, Guid prefab)
    {
        made.Remove(SceneSerializer.SourceKey);
        if (source[SceneSerializer.SourceKey] is { } sources)
        {
            made[SceneSerializer.SourceKey] = sources.DeepClone();
        }

        SetSource(made, prefab.ToString(), IdOf(source));
    }

    /// <summary>Saves only this change to the prefab and updates every other copy; the rest of what is different here stays only here.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone, or cannot take the change.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static (int Copies, int Files) Apply(EditorSession session, GameObject copy, PrefabChange change)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(change);
        if (change.PointsOutside)
        {
            throw new InvalidOperationException("It points at something that is not in the prefab, which cannot keep it.");
        }

        var pairing = new Pairing(session, copy, (JArray)BrlsJson.Parse(session.Serializer.SerializePrefab(copy))["gameObjects"]!);
        var before = (JObject)pairing.Document.DeepClone();
        var items = (JArray)pairing.Document["gameObjects"]!;
        switch (change.Kind)
        {
            case PrefabChangeKind.Value:
                var (their, own) = (Find(pairing.InPrefab, change.Part), Find(pairing.Own, pairing.ToCopy.GetValueOrDefault(change.Part, "")));
                var value = (own.Component is { } component ? ValuesOf(component) : ValuesOf(own.Item, root: false)).First(v => v.Key == change.Member).Value;
                Put(their.Item, their.Component, change.Member!, pairing.ForPrefab(value));
                break;

            case PrefabChangeKind.ObjectAdded:
                var added = Find(pairing.Own, change.Object).All().Where(n => !pairing.ToPrefab.ContainsKey(IdOf(n.Json))).ToList();
                foreach (var node in added)
                {
                    TakeNew(Owners(node));
                }

                foreach (var node in added)
                {
                    var made = (JObject)pairing.ForPrefab(node.Json)!;
                    OwnSources(made, node.Json);
                    items.Add(made);
                }

                break;

            case PrefabChangeKind.ObjectRemoved:
                var removed = pairing.InPrefab[change.Part].All().ToList();
                if (removed.Any(n => pairing.ToCopy.ContainsKey(IdOf(n.Json))))
                {
                    throw new InvalidOperationException("Something that was in this object is elsewhere in the copy. Apply that first.");
                }

                removed.ForEach(n => n.Json.Remove());
                break;

            case PrefabChangeKind.ObjectMoved:
                Move(pairing.InPrefab[change.Part], pairing.ToPrefab.GetValueOrDefault(Find(pairing.Own, change.Object).Json.Value<string>("parent") ?? ""));
                break;

            case PrefabChangeKind.ComponentAdded:
                var (item, fresh) = Find(pairing.Own, change.Component?.ToString() ?? "");
                TakeNew([fresh!]);
                var copied = (JObject)pairing.ForPrefab(fresh)!;
                OwnSources(copied, fresh!);
                var there = (JArray)Find(pairing.InPrefab, change.Part).Item["components"]!;
                there.Insert(Math.Min(((JArray)item["components"]!).IndexOf(fresh!), there.Count), copied);
                break;

            case PrefabChangeKind.ComponentRemoved:
                Find(pairing.InPrefab, change.Part).Component?.Remove();
                break;
        }

        InOrder(items, IdOf(pairing.Theirs.Json));
        ForgetOthers(Tree(pairing.Document), []);
        return Write(session, pairing.Prefab, pairing.Path, before, pairing.Document, (copy.Id.ToString(), pairing.ToPrefab));

        void TakeNew(IEnumerable<JObject> owners)
        {
            foreach (var id in owners.Select(IdOf))
            {
                pairing.ToPrefab[id] = pairing.InPrefab.Values.SelectMany(Owners).Any(o => IdOf(o) == id) ? Guid.NewGuid().ToString() : id;
            }
        }

        void OwnSources(JObject made, JObject from)
        {
            foreach (var (one, source) in Owners(made).Zip(Owners(from)))
            {
                one.Remove(SceneSerializer.SourceKey);
                if (source[SceneSerializer.SourceKey] is { } sources)
                {
                    one[SceneSerializer.SourceKey] = sources.DeepClone();
                }

                Forget(one, pairing.Prefab.ToString());
            }
        }
    }

    private static Node Find(Dictionary<string, Node> nodes, Guid id) =>
        nodes.GetValueOrDefault(id.ToString()) ?? throw new InvalidOperationException("This object is no longer in the copy.");

    /// <summary>The object or component with an id, and the object it is on.</summary>
    private static (JObject Item, JObject? Component) Find(Dictionary<string, Node> nodes, string id)
    {
        foreach (var node in nodes.Values)
        {
            if (Owners(node).FirstOrDefault(o => IdOf(o) == id) is { } found)
            {
                return (node.Json, ReferenceEquals(found, node.Json) ? null : found);
            }
        }

        throw new InvalidOperationException("What was changed is no longer there.");
    }

    private static void Move(Node node, string? parent)
    {
        if (parent is null || node.All().Any(n => IdOf(n.Json) == parent))
        {
            throw new InvalidOperationException("The object it was in is not there, or is inside it now. Put that right first.");
        }

        node.Json["parent"] = parent;
    }

    /// <summary>Puts the objects of a tree in the file as they stand in it: parents before their children.</summary>
    private static void InOrder(JArray items, string root)
    {
        var tree = Tree(items, root);
        Replace(items, tree, tree);
    }
}
