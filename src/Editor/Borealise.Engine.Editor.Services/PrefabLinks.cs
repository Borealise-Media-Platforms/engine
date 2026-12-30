// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Text;
using Borealise.Engine.Assets;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Keeps the copies of a prefab in step with it. A copy put in a scene remembers its prefab (<see cref="GameObject.Prefab"/>), and each
/// object and component in it which one of the prefab's it is (<see cref="GameObject.PrefabSources"/>).
/// <see cref="Apply"/> writes one copy back to the prefab and brings its changes to all others, in the open scene and in the
/// project's other scenes and prefabs; <see cref="Revert"/> makes a copy like the prefab again. What somebody changed on a copy
/// stays: a value follows the prefab only where the copy still had the prefab's old one. It works on the files' JSON, so components
/// whose scripts do not compile survive it. Where nothing is remembered (files of older engines), objects are matched by name and
/// place and components by type.
/// </summary>
public static partial class PrefabLinks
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

    /// <summary>Makes <paramref name="instance"/>, just made from the prefab, its copy: linked to it, with each part knowing which of the prefab's it is.</summary>
    public static void Link(EditorSession session, GameObject instance, Guid prefab)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(instance);
        instance.Prefab = new AssetRef(prefab);
        Remember(session, instance, prefab, []);
    }

    /// <summary>
    /// Lets the copies in a scene from an older engine remember what they were made from, while the names still say it: a child
    /// renamed after this is still the same one.
    /// </summary>
    internal static void Remember(EditorSession session, Scene scene)
    {
        var read = new Dictionary<Guid, (Node Tree, HashSet<string> Ids)?>();
        foreach (var copy in scene.GameObjects.Where(o => !o.Prefab.IsNone && !o.PrefabSources.ContainsKey(o.Prefab.Guid)).ToList())
        {
            Remember(session, copy, copy.Prefab.Guid, read);
        }
    }

    private static void Remember(EditorSession session, GameObject copy, Guid prefab, Dictionary<Guid, (Node Tree, HashSet<string> Ids)?> read)
    {
        if (!read.TryGetValue(prefab, out var known))
        {
            read[prefab] = known = TryRead(session, prefab);
        }

        if (known is not var (tree, ids))
        {
            return; // the prefab is gone or broken, which is told where it matters
        }

        var pairs = Pair(prefab.ToString(), Tree(BrlsJson.Parse(session.Serializer.SerializePrefab(copy))), tree);
        foreach (var gameObject in Below(copy).Prepend(copy))
        {
            gameObject.PrefabSources = With(gameObject.PrefabSources, gameObject.Id);
            foreach (var component in gameObject.Components.Where(c => c is not Transform))
            {
                component.PrefabSources = With(component.PrefabSources, component.Id);
            }
        }

        IReadOnlyDictionary<Guid, Guid> With(IReadOnlyDictionary<Guid, Guid> sources, Guid id) =>
            pairs.TryGetValue(id.ToString(), out var there) && ids.Contains(there) ? new Dictionary<Guid, Guid>(sources) { [prefab] = Guid.Parse(there) } : sources;
    }

    /// <summary>The prefab, and the ids that really are in its file (an object written by hand without one gets another each time).</summary>
    private static (Node Tree, HashSet<string> Ids)? TryRead(EditorSession session, Guid prefab)
    {
        if (session.Assets.Get(prefab) is not { } record)
        {
            return null;
        }

        try
        {
            var written = BrlsJson.Parse(File.ReadAllText(session.Assets.FullPath(prefab)));
            var ids = written.Descendants().OfType<JProperty>().Where(p => p.Name == "id").Select(p => p.Value is JValue { Value: string id } && Guid.TryParse(id, out var guid) ? guid.ToString() : "").ToHashSet();
            return (Tree(Read(session, prefab, record.Path)), ids);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or SerializationException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Makes a copy an ordinary object, which no longer follows its prefab.</summary>
    public static void Unlink(GameObject copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        var prefab = copy.Prefab.Guid;
        copy.Prefab = AssetRef.None;
        foreach (var gameObject in Below(copy).Prepend(copy))
        {
            gameObject.PrefabSources = Without(gameObject.PrefabSources, prefab);
            foreach (var component in gameObject.Components)
            {
                component.PrefabSources = Without(component.PrefabSources, prefab);
            }
        }
    }

    private static IReadOnlyDictionary<Guid, Guid> Without(IReadOnlyDictionary<Guid, Guid> sources, Guid prefab) =>
        sources.ContainsKey(prefab) ? sources.Where(s => s.Key != prefab).ToDictionary() : sources;

    /// <summary>
    /// The text of a new prefab made from <paramref name="root"/>, which is no copy of itself nor of the prefab the object came from.
    /// What points at objects of the scene outside it points at nothing (<see cref="PointsOutside"/>).
    /// </summary>
    /// <param name="variant">It keeps following the prefab the object is a copy of: what is different on the object is different in it.</param>
    internal static string NewPrefab(EditorSession session, GameObject root, bool variant = false)
    {
        var made = BrlsJson.Parse(session.Serializer.SerializePrefab(root));
        if (!variant)
        {
            ((JObject)made["gameObjects"]![0]!).Remove("prefab");
        }

        ForgetOthers(Tree(made), []);
        LeaveOutside(made, root);
        return BrlsJson.ToText(made);
    }

    /// <summary>Makes <paramref name="root"/> the copy of the prefab <see cref="NewPrefab"/> wrote, whose parts have the ids of its own.</summary>
    internal static void LinkToNew(GameObject root, Guid prefab)
    {
        Unlink(root);
        root.Prefab = new AssetRef(prefab);
        foreach (var gameObject in Below(root).Prepend(root))
        {
            gameObject.PrefabSources = new Dictionary<Guid, Guid>(gameObject.PrefabSources) { [prefab] = gameObject.Id };
            foreach (var component in gameObject.Components.Where(c => c is not Transform))
            {
                component.PrefabSources = new Dictionary<Guid, Guid>(component.PrefabSources) { [prefab] = component.Id };
            }
        }
    }

    /// <summary>What an object's text is when it is copied to another place: only whole copies in it still follow their prefabs.</summary>
    internal static string ForCopying(string json)
    {
        if (!json.Contains($"\"{SceneSerializer.SourceKey}\"", StringComparison.Ordinal))
        {
            return json;
        }

        var document = BrlsJson.Parse(json);
        ForgetOthers(Tree(document), []);
        return BrlsJson.ToText(document);
    }

    /// <summary>Forgets the sources in prefabs of which nothing from the top of the tree down is a copy.</summary>
    private static void ForgetOthers(Node node, HashSet<string> copies)
    {
        if (node.Json.Value<string>("prefab") is { } link && AssetRef.TryParse(link, out var prefab))
        {
            copies = [.. copies, prefab.Guid.ToString()];
        }

        foreach (var owner in Owners(node))
        {
            foreach (var source in (owner[SceneSerializer.SourceKey] as JObject)?.Properties().Where(s => !copies.Contains(s.Name)).ToList() ?? [])
            {
                Forget(owner, source.Name);
            }
        }

        foreach (var child in node.Children)
        {
            ForgetOthers(child, copies);
        }
    }

    /// <summary>
    /// The members of an object that point at objects of the scene outside it ("Turret: Target"). A prefab cannot keep them: they point
    /// at nothing there, and the copy keeps its own.
    /// </summary>
    public static IReadOnlyList<string> PointsOutside(EditorSession session, GameObject copy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(copy);
        return LeaveOutside(BrlsJson.Parse(session.Serializer.SerializePrefab(copy)), copy);
    }

    /// <summary>Points what points at the scene around <paramref name="copy"/> at nothing; returns the members.</summary>
    private static List<string> LeaveOutside(JObject document, GameObject copy)
    {
        var inside = Below(copy).Prepend(copy).ToHashSet();
        var outside = copy.Scene.GameObjects.Where(o => !inside.Contains(o)).SelectMany(o => o.Components.Select(c => c.Id).Append(o.Id)).Select(id => id.ToString()).ToHashSet();
        outside.ExceptWith(document["gameObjects"]!.OfType<JObject>().SelectMany(Owners).Select(IdOf)); // the object a prefab was made from has the ids of the prefab's
        var members = new List<string>();
        foreach (var item in document["gameObjects"]!.OfType<JObject>())
        {
            foreach (var data in (item["components"] as JArray ?? []).OfType<JObject>().Select(c => c["data"]).OfType<JObject>())
            {
                foreach (var value in data.Descendants().OfType<JValue>().Where(v => v.Value is string id && outside.Contains(id)).ToList())
                {
                    var member = value.Ancestors().OfType<JProperty>().First(p => ReferenceEquals(p.Parent, data)).Name;
                    members.Add($"{item.Value<string>("name")}: {InspectableMember.Nicify(char.ToUpperInvariant(member[0]) + member[1..])}");
                    value.Value = null;
                }
            }
        }

        return [.. members.Distinct()];
    }

    /// <summary>
    /// Saves <paramref name="copy"/> to its prefab and updates every other copy. Returns how many others, and in how many files.
    /// What points outside the copy is not saved (<see cref="PointsOutside"/>).
    /// </summary>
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
        LeaveOutside(before, copy); // an older engine saved them: a copy that points there does so on its own account
        var after = BrlsJson.Parse(session.Serializer.SerializePrefab(copy));
        LeaveOutside(after, copy);
        var ids = GiveIdsOf(prefab, before, after);
        var root = (JObject)after["gameObjects"]![0]!;
        FollowSame(before, after);
        ForgetOthers(Tree(after), []);
        root["name"] = before["gameObjects"]![0]!["name"]!.DeepClone(); // "Enemy 3" is what this copy is called
        foreach (var place in new[] { "localPosition", "localRotation" })
        {
            root["transform"]![place] = before["gameObjects"]![0]!["transform"]![place]!.DeepClone(); // where one copy stands is its own matter
        }

        return Write(session, prefab, path, before, after, (copy.Id.ToString(), ids));
    }

    /// <summary>Gives a prefab a new content that came from outside (a map drawn again) and updates every copy of it. Returns how many, and in how many files.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static (int Copies, int Files) Replace(EditorSession session, Guid prefab, string json)
    {
        ArgumentNullException.ThrowIfNull(session);
        var path = PathOf(session, prefab);
        var (before, after) = (Read(session, prefab, path), BrlsJson.Parse(json));
        GiveIdsOf(prefab, before, after);
        return Write(session, prefab, path, before, after, null);
    }

    /// <summary>Saves the prefab that is open by itself (<see cref="EditorSession.InPrefab"/>) and updates every copy of it.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone, has no object, or contains a copy of itself.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    internal static (int Copies, int Files) SaveOpen(EditorSession session, Guid prefab, string json)
    {
        var path = PathOf(session, prefab);
        var (before, after) = (Read(session, prefab, path), BrlsJson.Parse(json));
        if (after["gameObjects"]!.Count(o => o.Value<string>("parent") is null) != 1)
        {
            throw new InvalidOperationException("A prefab has one object at the top, with the others in it.");
        }

        if (Owners((JObject)before["gameObjects"]![0]!).Select(IdOf).First() != IdOf(Tree(after).Json))
        {
            GiveIdsOf(prefab, before, after); // a file written by hand without ids
        }

        ForgetOthers(Tree(after), []);
        return Write(session, prefab, path, before, after, null, editing: true);
    }

    /// <summary>A variant follows its own prefab as before, whatever copy it is written from.</summary>
    private static void FollowSame(JObject before, JObject after)
    {
        var (was, root) = (Tree(before), (JObject)after["gameObjects"]![0]!);
        if (was.Json.Value<string>("prefab") is not { } link || !AssetRef.TryParse(link, out var followed))
        {
            root.Remove("prefab");
            return;
        }

        root["prefab"] = link;
        var (of, known) = (followed.Guid.ToString(), was.All().SelectMany(Owners).DistinctBy(IdOf).ToDictionary(IdOf));
        foreach (var owner in Tree(after).All().SelectMany(Owners))
        {
            Forget(owner, of);
            if (known.TryGetValue(IdOf(owner), out var same) && SourceOf(same, of) is { } source)
            {
                SetSource(owner, of, source);
            }
        }
    }

    /// <summary>The text of a new variant of a prefab: a prefab that is a copy of it, and follows it where nothing else was chosen.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    internal static string NewVariant(EditorSession session, Guid of, string name)
    {
        var made = Read(session, of, PathOf(session, of));
        var items = (JArray)made["gameObjects"]!;
        var ids = items.OfType<JObject>().SelectMany(Owners).Select(IdOf).Distinct().ToDictionary(id => id, _ => Guid.NewGuid().ToString());
        foreach (var item in items.OfType<JObject>().ToList())
        {
            var copy = (JObject)Mapped(item, ids);
            foreach (var (one, source) in Owners(copy).Zip(Owners(item)))
            {
                SetSource(one, of.ToString(), IdOf(source));
            }

            item.Replace(copy);
        }

        var root = Tree(made).Json;
        root["prefab"] = new AssetRef(of).ToString();
        (root["name"], made["name"]) = (name, name);
        ForgetOthers(Tree(made), []);
        return BrlsJson.ToText(made);
    }

    /// <summary>The prefabs whose copies are in a prefab or scene, and the one it is a variant of.</summary>
    private static IEnumerable<Guid> LinksOf(JObject document) =>
        (document["gameObjects"] as JArray ?? []).OfType<JObject>().Select(o => AssetRef.TryParse(o.Value<string>("prefab") ?? "", out var link) ? link.Guid : Guid.Empty).Where(g => g != Guid.Empty).Distinct();

    /// <summary>A prefab in itself, through whatever is between, would never end.</summary>
    private static void RefuseLoop(EditorSession session, Guid prefab, JObject after)
    {
        var (seen, left) = (new HashSet<Guid>(), new Stack<Guid>(LinksOf(after)));
        while (left.TryPop(out var link))
        {
            if (link == prefab)
            {
                throw new InvalidOperationException("This prefab contains a copy or a variant of itself, which would never end. Unlink it first.");
            }

            if (seen.Add(link) && session.Assets.Get(link) is { Type: AssetTypes.Prefab } && File.Exists(session.Assets.FullPath(link)))
            {
                foreach (var next in LinksOf(BrlsJson.Parse(File.ReadAllText(session.Assets.FullPath(link)))))
                {
                    left.Push(next);
                }
            }
        }
    }

    /// <summary>
    /// Gives the parts of <paramref name="after"/> the ids they have in the prefab, by which its copies know them; new parts keep
    /// their own. Returns the ids given, by the ones they had.
    /// </summary>
    private static Dictionary<string, string> GiveIdsOf(Guid prefab, JObject before, JObject after)
    {
        var (was, now) = (Tree(before), Tree(after));
        var ids = Pair(prefab.ToString(), now, was);
        var taken = was.All().SelectMany(Owners).Select(IdOf).ToHashSet();
        foreach (var id in now.All().SelectMany(Owners).Select(IdOf).Where(id => !ids.ContainsKey(id)).ToList())
        {
            ids[id] = taken.Contains(id) ? Guid.NewGuid().ToString() : id;
        }

        var items = (JArray)after["gameObjects"]!;
        foreach (var item in items.OfType<JObject>().ToList())
        {
            item.Replace(Mapped(item, ids));
        }

        return ids;
    }

    /// <param name="from">The copy that is what the prefab is to be, and which of the prefab's ids its parts have there.</param>
    /// <param name="editing">The prefab is the one that is open: it is saved, and undo belongs to the scene under it.</param>
    private static (int Copies, int Files) Write(EditorSession session, Guid prefab, string path, JObject before, JObject after, (string Copy, Dictionary<string, string> Ids)? from, bool editing = false)
    {
        RefuseLoop(session, prefab, after);

        // The other files first: they are read while the prefab still is what their copies were made from.
        var changed = new Dictionary<string, string>();
        var copies = 0;
        session.History.Commit();
        var scene = BrlsJson.Parse(session.Capture());
        var text = BrlsJson.ToText(scene);
        var below = session.Below.Select(b => (Held: b, Document: BrlsJson.Parse(b.Text))).ToList();
        var (left, done) = (new Queue<(Guid Prefab, JObject Before, JObject After, string? Except)>([(prefab, before, after, from?.Copy)]), new HashSet<Guid> { prefab });
        while (left.TryDequeue(out var one))
        {
            foreach (var user in session.Assets.GetDependents(one.Prefab).Where(a => a.Type is AssetTypes.Scene or AssetTypes.Prefab && a.Path != session.ScenePath && a.Guid != one.Prefab && !session.Below.Any(b => !b.IsPrefab && b.Path == a.Path)))
            {
                var was = changed.TryGetValue(user.Path, out var already) ? already : File.ReadAllText(session.Assets.FullPath(user.Guid));
                var document = BrlsJson.Parse(was);
                if (document["gameObjects"] is not JArray || Update(document, one.Prefab, one.Before, one.After, null) is not (var updated and > 0))
                {
                    continue;
                }

                changed[user.Path] = BrlsJson.ToText(document);
                copies += updated;
                if (user.Type == AssetTypes.Prefab && Tree(document).Json.Value<string>("prefab") == new AssetRef(one.Prefab).ToString() && done.Add(user.Guid))
                {
                    left.Enqueue((user.Guid, Normal(session, was, user.Path), Normal(session, changed[user.Path], user.Path), null)); // a variant: its copies follow it, not this one
                }
            }

            copies += editing ? 0 : Update(scene, one.Prefab, one.Before, one.After, one.Except);
            foreach (var (held, document) in below)
            {
                var updated = Update(document, one.Prefab, one.Before, one.After, null);
                copies += held.IsPrefab ? 0 : updated; // a prefab's file is among those above
            }
        }

        if (from is { } source)
        {
            foreach (var owner in Tree((JArray)scene["gameObjects"]!, source.Copy).All().SelectMany(Owners))
            {
                if (source.Ids.TryGetValue(IdOf(owner), out var id))
                {
                    SetSource(owner, prefab.ToString(), id); // what was new in the copy is the prefab's now
                }
            }
        }

        changed[path] = BrlsJson.ToText(after);
        var old = changed.Keys.ToDictionary(p => p, p => File.ReadAllText(AssetPaths.Resolve(session.Assets.AssetsDirectory, p)));
        session.Assets.WriteFiles(changed.ToDictionary(c => c.Key, c => Encoding.UTF8.GetBytes(c.Value)));
        session.Wrote(old, changed);
        var kept = below.Select(b => (b.Held, Old: b.Held.Text, New: BrlsJson.ToText(b.Document))).Where(b => b.Old != b.New).ToList();
        kept.ForEach(b => b.Held.Take(b.New));
        if (editing)
        {
            return (copies, changed.Count - 1); // undo in the prefab changes the prefab; saving it again brings that to the copies
        }

        if (BrlsJson.ToText(scene) is var now && now != text)
        {
            session.Rewrite(now, "Apply Prefab");
        }

        session.History.CommitWith("Apply Prefab", () =>
        {
            PutBack(session, changed, old);
            kept.Where(b => b.Held.Text == b.New).ToList().ForEach(b => b.Held.Take(b.Old));
        }, () =>
        {
            PutBack(session, old, changed);
            kept.Where(b => b.Held.Text == b.Old).ToList().ForEach(b => b.Held.Take(b.New));
        });

        return (copies, changed.Count - 1); // the prefab itself is no other file
    }

    /// <summary>Undo and redo: the files get their other text, except those something else has changed or taken away since.</summary>
    internal static void PutBack(EditorSession session, Dictionary<string, string> from, Dictionary<string, string> to)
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
        session.Wrote(from, files.Keys.ToDictionary(p => p, p => to[p]));
    }

    /// <summary>Makes <paramref name="copy"/> like its prefab again; its name and place stay. One undo step.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public static void Revert(EditorSession session, GameObject copy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(copy);
        var prefab = Read(session, copy.Prefab.Guid, PathOf(session, copy.Prefab.Guid));
        var scene = BrlsJson.Parse(session.Capture());
        var items = (JArray)scene["gameObjects"]!;
        var mine = Tree(items, copy.Id.ToString());
        var same = new JObject { ["gameObjects"] = new JArray(mine.All().Select(n => n.Json.DeepClone())) };
        var ids = GiveIdsOf(copy.Prefab.Guid, prefab, same);
        Replace(items, mine, new Merge(copy.Prefab.Guid.ToString(), Tree(same), Tree(prefab), mine, ids).Run()); // against itself nothing counts as changed
        session.Rewrite(BrlsJson.ToText(scene), "Revert to Prefab");
    }

    private static string PathOf(EditorSession session, Guid prefab) =>
        session.Assets.Get(prefab)?.Path ?? throw new InvalidOperationException("The prefab of this object no longer exists.");

    private static IEnumerable<GameObject> Below(GameObject gameObject) =>
        gameObject.Transform.Children.SelectMany(c => Below(c.GameObject).Prepend(c.GameObject));

    /// <summary>The prefab as the serializer writes it today: a file written by hand leaves defaults out.</summary>
    private static JObject Read(EditorSession session, Guid prefab, string path) => Normal(session, File.ReadAllText(session.Assets.FullPath(prefab)), path);

    private static JObject Normal(EditorSession session, string text, string path)
    {
        var loaded = session.Serializer.Deserialize(text, path).Scene;
        return loaded.RootObjects is [var root] ? BrlsJson.Parse(session.Serializer.SerializePrefab(root)) : throw new InvalidOperationException($"'{path}' must have exactly one root object.");
    }

    private static int Update(JObject document, Guid prefab, JObject before, JObject after, string? except)
    {
        var items = (JArray)document["gameObjects"]!;
        var link = new AssetRef(prefab).ToString();
        var ids = items.OfType<JObject>().Where(o => o.Value<string>("prefab") == link && o.Value<string>("id") != except).Select(IdOf).ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        var (was, now) = (Tree(before), Tree(after));
        foreach (var id in ids)
        {
            var mine = Tree(items, id);
            Replace(items, mine, new Merge(prefab.ToString(), was, now, mine, Pair(prefab.ToString(), mine, was, now)).Run());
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

    private static IEnumerable<JObject> Components(Node? node) => (node?.Json["components"] as JArray ?? []).OfType<JObject>();

    /// <summary>An object and its components: what has an id, and may know its source.</summary>
    private static IEnumerable<JObject> Owners(Node node) => Owners(node.Json);

    private static IEnumerable<JObject> Owners(JObject item) => (item["components"] as JArray ?? []).OfType<JObject>().Prepend(item);

    private static string? SourceOf(JObject owner, string prefab) => (owner[SceneSerializer.SourceKey] as JObject)?.Value<string>(prefab);

    private static void SetSource(JObject owner, string prefab, string id)
    {
        if (owner[SceneSerializer.SourceKey] is not JObject sources)
        {
            sources = [];
            var before = owner.Property("prefab") ?? owner.Property("parent") ?? owner.Property("id"); // where the serializer puts it
            var property = new JProperty(SceneSerializer.SourceKey, sources);
            if (before is null)
            {
                owner.Add(property);
            }
            else
            {
                before.AddAfterSelf(property);
            }
        }

        sources[prefab] = id;
    }

    private static void Forget(JObject owner, string prefab)
    {
        if (owner[SceneSerializer.SourceKey] is JObject sources && sources.Remove(prefab) && sources.Count == 0)
        {
            owner.Remove(SceneSerializer.SourceKey);
        }
    }

    /// <summary>
    /// Which part of the prefab each part of a copy is: the prefab's ids by the copy's. By what the copy remembers; else by name and
    /// place among those that are left, and components by type.
    /// </summary>
    /// <param name="versions">The prefab, from what the copy was made of to what it is now; both have the same ids for the same parts.</param>
    private static Dictionary<string, string> Pair(string prefab, Node mine, params Node[] versions)
    {
        var (pairs, taken) = (new Dictionary<string, string>(), new Dictionary<string, string>()); // the prefab's by the copy's, and the other way round
        void Take(JObject theirs, JObject own)
        {
            if (!pairs.ContainsKey(IdOf(own)) && taken.TryAdd(IdOf(theirs), IdOf(own)))
            {
                pairs[IdOf(own)] = IdOf(theirs);
            }
        }

        var objects = versions.SelectMany(v => v.All()).ToLookup(n => IdOf(n.Json));
        var known = versions.SelectMany(v => v.All()).SelectMany(Owners).Select(IdOf).ToHashSet();
        var nodes = mine.All().DistinctBy(n => IdOf(n.Json)).ToDictionary(n => IdOf(n.Json));
        Take(versions[0].Json, mine.Json);
        foreach (var own in mine.All())
        {
            if (SourceOf(own.Json, prefab) is { } id && objects[id].FirstOrDefault() is { } theirs)
            {
                Take(theirs.Json, own.Json);
            }
        }

        var seen = new HashSet<string>(); // of the versions before
        foreach (var version in versions)
        {
            foreach (var theirs in version.All()) // parents before their children
            {
                if (!taken.TryGetValue(IdOf(theirs.Json), out var there) || !nodes.TryGetValue(there, out var own))
                {
                    continue;
                }

                foreach (var component in Components(own))
                {
                    if (SourceOf(component, prefab) is { } id && Components(theirs).FirstOrDefault(c => IdOf(c) == id) is { } same)
                    {
                        Take(same, component);
                    }
                }

                ByName(Components(theirs), Components(own), "type");
                ByName(theirs.Children.Select(c => c.Json), own.Children.Select(c => c.Json), "name");
            }

            seen.UnionWith(version.All().SelectMany(Owners).Select(IdOf));
        }

        return pairs;

        void ByName(IEnumerable<JObject> theirs, IEnumerable<JObject> own, string name)
        {
            List<JObject> Theirs() => [.. theirs.Where(t => !taken.ContainsKey(IdOf(t)) && !seen.Contains(IdOf(t)))];
            List<JObject> Own() => [.. own.Where(o => !pairs.ContainsKey(IdOf(o)) && !(SourceOf(o, prefab) is { } id && known.Contains(id)))]; // the others are copies of a part
            IEnumerable<((string, int) Key, JObject Item)> Keyed(List<JObject> items) => items.GroupBy(i => i.Value<string>(name) ?? "").SelectMany(g => g.Select((item, i) => ((g.Key, i), item)));
            var named = Keyed(Theirs()).ToDictionary(t => t.Key, t => t.Item);
            foreach (var (key, item) in Keyed(Own()))
            {
                if (named.TryGetValue(key, out var same))
                {
                    Take(same, item);
                }
            }

            // A part of a prefab inside this one, which that one brought here: both know what it is there.
            foreach (var item in Own().Where(o => o["prefab"] is null && o[SceneSerializer.SourceKey] is JObject))
            {
                if (Theirs().FirstOrDefault(t => t["prefab"] is null && ((JObject)item[SceneSerializer.SourceKey]!).Properties().Any(s => s.Name != prefab && SourceOf(t, s.Name) == (string?)s.Value)) is { } same)
                {
                    Take(same, item);
                }
            }
        }
    }

    /// <summary>A copy of a part of a file with other ids in it, but not where it says which part of another file it is.</summary>
    private static JToken Mapped(JToken token, Dictionary<string, string> ids)
    {
        var copy = token.DeepClone();
        var sources = copy is JObject owner && owner["id"] is not null ? Owners(owner).Select(o => o[SceneSerializer.SourceKey]).OfType<JObject>().ToHashSet<JToken>(ReferenceEqualityComparer.Instance) : [];
        foreach (var value in (copy as JContainer)?.DescendantsAndSelf().OfType<JValue>().ToList() ?? [])
        {
            if (value.Value is string id && ids.TryGetValue(id, out var mine) && !sources.Contains(value.Parent?.Parent!))
            {
                value.Value = mine;
            }
        }

        return copy is JValue { Value: string only } && ids.TryGetValue(only, out var one) ? new JValue(one) : copy;
    }

    /// <summary>One copy, the prefab it was made from and the prefab as it is now, with the same ids for the same parts.</summary>
    /// <param name="pairs">Which of the prefab's parts each of the copy's is (<see cref="Pair"/>); others are the copy's own.</param>
    private sealed class Merge(string prefab, Node before, Node after, Node mine, Dictionary<string, string> pairs)
    {
        private readonly Dictionary<string, string> _ids = pairs.ToDictionary(p => p.Value, p => p.Key); // the copy's, by the prefab's
        private readonly Dictionary<string, Node> _old = before.All().ToDictionary(n => IdOf(n.Json));
        private readonly Dictionary<string, Node> _now = after.All().ToDictionary(n => IdOf(n.Json));
        private readonly Dictionary<string, Node> _mine = mine.All().DistinctBy(n => IdOf(n.Json)).ToDictionary(n => IdOf(n.Json));
        private readonly HashSet<string> _moved = []; // the prefab's ids of what somebody put elsewhere in this copy: it stays there
        private int _kept;

        public Node Run()
        {
            foreach (var id in _old.Values.Concat(_now.Values).SelectMany(Owners).Select(IdOf).Where(id => !_ids.ContainsKey(id)).ToList())
            {
                _ids[id] = Guid.NewGuid().ToString();
            }

            foreach (var parent in _mine.Values)
            {
                _moved.UnionWith(parent.Children.Select(c => pairs.GetValueOrDefault(IdOf(c.Json))).OfType<string>()
                    .Where(id => _old.TryGetValue(id, out var old) && old.Json.Value<string>("parent") != pairs.GetValueOrDefault(IdOf(parent.Json))));
            }

            var merged = Merged(after, mine, root: true);
            if (_moved.Count > 0)
            {
                // Where it was put may be gone from the prefab, or be inside it now: then the prefab's place counts.
                var kept = _kept;
                _kept = 0;
                _moved.Clear();
                var inPlace = Merged(after, mine, root: true);
                merged = _kept > kept ? inPlace : merged;
            }

            return merged;
        }

        private Node Merged(Node now, Node mine, bool root = false)
        {
            _kept++;
            var old = _old.GetValueOrDefault(IdOf(now.Json));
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

            var olds = Components(old).ToDictionary(IdOf);
            var own = Components(mine).Where(c => pairs.ContainsKey(IdOf(c))).DistinctBy(IdOf).ToDictionary(c => pairs[IdOf(c)]);
            var components = new JArray();
            foreach (var component in Components(now))
            {
                var id = IdOf(component);
                if (own.TryGetValue(id, out var same))
                {
                    var was = olds.GetValueOrDefault(id);
                    var merged = (JObject)same.DeepClone();
                    merged["enabled"] = Pick(was?["enabled"], component["enabled"], merged["enabled"]);
                    var data = merged["data"] as JObject ?? [];
                    foreach (var value in (component["data"] as JObject ?? []).Properties())
                    {
                        data[value.Name] = Pick(was?["data"]?[value.Name], value.Value, data[value.Name]);
                    }

                    merged["data"] = data;
                    SetSource(merged, prefab, id);
                    components.Add(merged);
                }
                else if (!olds.ContainsKey(id)) // else somebody took it off this copy
                {
                    components.Add(Made(component));
                }
            }

            foreach (var component in Components(mine).Where(c => !pairs.ContainsKey(IdOf(c))))
            {
                components.Add(Own(component)); // this copy's own addition
            }

            json["components"] = components;
            SetSource(json, prefab, IdOf(now.Json));
            return With(json, now, mine);
        }

        /// <summary>The object with its children: the prefab's, then what was put there in this copy.</summary>
        private Node With(JObject json, Node? now, Node? mine)
        {
            var children = new List<Node>();
            foreach (var child in now?.Children ?? [])
            {
                var id = IdOf(child.Json);
                if (_mine.TryGetValue(_ids[id], out var same))
                {
                    if (!_moved.Contains(id))
                    {
                        children.Add(Merged(child, same));
                    }
                }
                else if (!_old.ContainsKey(id)) // else somebody took it off this copy
                {
                    children.Add(With((JObject)Made(child.Json), child, null));
                }
            }

            foreach (var child in mine?.Children ?? [])
            {
                var id = pairs.GetValueOrDefault(IdOf(child.Json));
                if (id is null || (_moved.Contains(id) && !_now.ContainsKey(id)))
                {
                    children.Add(With(Own(child.Json), null, child));
                }
                else if (_moved.Contains(id))
                {
                    children.Add(Merged(_now[id], child));
                }
            }

            foreach (var child in children.Where(c => c.Json.Value<string>("parent") != IdOf(json)))
            {
                child.Json["parent"] = IdOf(json);
            }

            return new Node(json, children);
        }

        /// <summary>What is new in the prefab, for this copy.</summary>
        private JObject Made(JObject item)
        {
            var made = (JObject)Mapped(item, _ids);
            foreach (var (one, source) in Owners(made).Zip(Owners(item)))
            {
                SetSource(one, prefab, IdOf(source));
            }

            return made;
        }

        /// <summary>This copy's own object or component, which is none of the prefab's.</summary>
        private JObject Own(JObject item)
        {
            var own = (JObject)item.DeepClone();
            foreach (var one in Owners(own).ToList())
            {
                Forget(one, prefab);
            }

            return own;
        }

        /// <summary>The prefab's value now, unless this copy's is not the one the prefab had: then it is an own one and stays.</summary>
        private JToken? Pick(JToken? old, JToken? now, JToken? mine) =>
            now is not null && (mine is null || old is null || Same(Mapped(old, _ids), mine)) ? Mapped(now, _ids) : mine?.DeepClone();
    }

    private static bool Same(JToken a, JToken b) => (a, b) switch
    {
        (JObject x, JObject y) => x.Count == y.Count && x.Properties().All(p => y[p.Name] is { } other && Same(p.Value, other)),
        (JArray x, JArray y) => x.Count == y.Count && x.Zip(y).All(p => Same(p.First, p.Second)),
        _ when a.Type is JTokenType.Integer or JTokenType.Float && b.Type is JTokenType.Integer or JTokenType.Float => Math.Abs(a.Value<double>() - b.Value<double>()) < 1e-5,
        _ => JToken.DeepEquals(a, b),
    };
}
