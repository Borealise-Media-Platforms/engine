// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Services;

/// <summary>What was carried over from the game, for the Console.</summary>
/// <param name="Done">"Transform of 'Lamp'", or "'Coin'" for an object made while playing.</param>
/// <param name="Lost">"Target of 'Turret'": it pointed at something that was made while playing and not kept.</param>
public sealed record KeptResult(IReadOnlyList<string> Done, IReadOnlyList<string> Lost);

/// <summary>
/// What the user wants to keep of the running game. A component is written down when it is marked, and again whenever the user
/// changes it after that; what the game does to it later does not count, and destroying it takes nothing away. An object that was
/// made while playing is kept whole, with what is under it. <see cref="Apply"/> puts all of it into the edited scene as one undo step.
/// Only saved values are held, so the game's code can be swapped meanwhile.
/// </summary>
public sealed class KeptChanges(EditorSession session)
{
    public const string UndoLabel = "Keep Changes from the Game";

    private readonly Dictionary<(Guid Object, string Type), KeptComponent> _components = [];
    private readonly Dictionary<Guid, KeptObject> _objects = [];

    public int Count => _components.Count + _objects.Count;

    /// <summary>Whether the object is in the edited scene too; one that is not was made while playing.</summary>
    public bool IsMade(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        return session.Scene.FindById(gameObject.Id) is null;
    }

    public bool IsKept(Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return _components.ContainsKey(KeyOf(component)) || KeptAbove(component.GameObject) is not null;
    }

    /// <summary>Marks the component, or the whole object when it was made while playing.</summary>
    /// <exception cref="InvalidOperationException">Something in a made object cannot be saved.</exception>
    public void Keep(Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        var gameObject = component.GameObject;
        if (IsMade(gameObject))
        {
            if (KeptAbove(gameObject) is null)
            {
                _objects[gameObject.Id] = Write(gameObject);
            }
        }
        else
        {
            _components[KeyOf(component)] = Write(component);
        }
    }

    public void Forget(Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        _components.Remove(KeyOf(component));
        while (KeptAbove(component.GameObject) is { } above)
        {
            _objects.Remove(above);
        }
    }

    public void Clear()
    {
        _components.Clear();
        _objects.Clear();
    }

    /// <summary>The user changed these objects in the running game: what is kept of that is written down anew, and the rest stays as it was marked.</summary>
    /// <param name="edited">The type of component that was changed. Null when it is not known: then all count but the place, which the game changes most.</param>
    public void Changed(IEnumerable<GameObject> gameObjects, Type? edited = null)
    {
        ArgumentNullException.ThrowIfNull(gameObjects);
        if (Count == 0)
        {
            return;
        }

        foreach (var gameObject in gameObjects.Where(o => !o.IsDestroyed))
        {
            foreach (var component in gameObject.Components.Where(c => (edited is null ? c is not Transform : c.GetType() == edited) && _components.ContainsKey(KeyOf(c))))
            {
                _components[KeyOf(component)] = Write(component);
            }

            if (KeptAbove(gameObject) is { } above && gameObject.Scene.FindById(above) is { } root)
            {
                _objects[above] = Merge(_objects[above], Write(root), gameObject.Id, edited);
            }
        }
    }

    /// <summary>A made object as it was kept, with only what the user changed on one object of it taken from how it is now.</summary>
    private static KeptObject Merge(KeptObject kept, KeptObject now, Guid changed, Type? edited)
    {
        var items = kept.Items.ToList();
        var at = items.FindIndex(i => IdOf(i) == changed);
        var fresh = now.Items.First(i => IdOf(i) == changed);
        if (at < 0) // it was put under the kept one since, by the user: it comes along with what is under it
        {
            var added = new HashSet<Guid> { changed };
            foreach (var item in now.Items.Where(i => IdOf(i) == changed || (Guid.TryParse(i.Value<string>("parent"), out var parent) && added.Contains(parent))))
            {
                added.Add(IdOf(item));
                items.RemoveAll(i => IdOf(i) == IdOf(item));
                items.Add(item);
            }

            return kept with { Items = [.. items], References = [.. kept.References, .. now.References] };
        }

        var mine = (JObject)items[at].DeepClone();
        if (edited == typeof(Transform))
        {
            (mine["transform"], mine["parent"]) = (fresh["transform"]!.DeepClone(), fresh["parent"]?.DeepClone());
        }
        else if (edited is null)
        {
            var next = (JObject)fresh.DeepClone();
            (next["transform"], next["parent"]) = (mine["transform"]!.DeepClone(), mine["parent"]?.DeepClone());
            mine = next;
        }
        else
        {
            var components = (JArray)mine["components"]!;
            foreach (var component in ((JArray)fresh["components"]!).OfType<JObject>().Where(c => c.Value<string>("type") == ComponentRegistry.IdOf(edited)))
            {
                if (components.OfType<JObject>().FirstOrDefault(c => c.Value<string>("id") == component.Value<string>("id")) is { } old)
                {
                    old.Replace(component.DeepClone());
                }
                else
                {
                    components.Add(component.DeepClone());
                }
            }
        }

        items[at] = mine;
        return kept with
        {
            Items = [.. items],
            Name = at == 0 ? mine.Value<string>("name") ?? kept.Name : kept.Name,
            Place = at == 0 && edited == typeof(Transform) ? now.Place : kept.Place,
            References = [.. kept.References, .. now.References],
        };
    }

    private static Guid IdOf(JObject item) => Guid.Parse(item.Value<string>("id")!);

    /// <summary>Puts what was kept into the edited scene, as one undo step, and forgets it.</summary>
    public KeptResult Apply()
    {
        if (Count == 0)
        {
            return new KeptResult([], []);
        }

        var (components, objects) = (_components.Values.ToArray(), _objects.Values.OrderBy(o => o.Depth).ToArray());
        Clear();
        session.History.Commit(); // what was done before Play is a step of its own
        var before = session.Capture();
        var scene = BrlsJson.Parse(before);
        var items = (JArray)scene["gameObjects"]!;
        var byId = items.OfType<JObject>().ToDictionary(o => o.Value<string>("id")!, StringComparer.OrdinalIgnoreCase);
        var (done, lost, places) = (new List<string>(), new List<string>(), new List<(Guid Object, KeptPlace Place)>());

        foreach (var made in objects)
        {
            AddObject(made, items, byId);
            places.Add((made.Id, made.Place));
            done.Add($"'{made.Name}'");
        }

        var data = new List<(JObject Data, JObject? Before, HashSet<string> References, string Owner)>();
        foreach (var one in components)
        {
            if (!byId.TryGetValue(one.Object.ToString(), out var owner))
            {
                continue; // cannot be: nothing takes objects out of the edited scene while the game runs
            }

            done.Add($"{one.Name} of '{one.ObjectName}'");
            if (one.Place is { } place)
            {
                places.Add((one.Object, place));
                continue;
            }

            var list = (JArray)(owner["components"] ??= new JArray());
            var mine = list.OfType<JObject>().FirstOrDefault(c => c.Value<string>("type") == one.Type);
            var old = mine?["data"] as JObject;
            var now = (JObject)one.Json.DeepClone();
            if (mine is null)
            {
                list.Add(now); // added while playing
            }
            else
            {
                now["id"] = mine["id"]!.DeepClone();
                if (mine["source"] is { } source)
                {
                    now.Property("id")!.AddAfterSelf(new JProperty("source", source.DeepClone())); // still that part of its prefab
                }

                mine.Replace(now);
            }

            data.Add(((JObject)now["data"]!, old, one.References, one.ObjectName));
        }

        data.AddRange(objects.SelectMany(o => o.Items).Select(i => byId[i.Value<string>("id")!])
            .SelectMany(o => (o["components"] as JArray ?? []).OfType<JObject>().Select(c => ((JObject)c["data"]!, (JObject?)null, objects.SelectMany(k => k.References).ToHashSet(), o.Value<string>("name") ?? ""))));
        var ids = byId.Keys.Concat(items.OfType<JObject>().SelectMany(o => (o["components"] as JArray ?? []).OfType<JObject>()).Select(c => c.Value<string>("id") ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (values, old, references, owner) in data)
        {
            lost.AddRange(PutBackReferences(values, old, references, ids).Select(name => $"{name} of '{owner}'"));
        }

        var json = BrlsJson.ToText(scene);
        if (json != before || places.Count > 0)
        {
            session.Rewrite(json, UndoLabel);
            foreach (var (id, place) in places)
            {
                if (session.Scene.FindById(id) is { } gameObject)
                {
                    place.Give(gameObject.Transform);
                }
            }

            if (!session.History.Commit())
            {
                session.NothingChanged(before);
            }
        }

        return new KeptResult(done, [.. lost.Distinct()]);
    }

    /// <summary>The kept object that takes this one along: itself, or one above it.</summary>
    private Guid? KeptAbove(GameObject gameObject)
    {
        for (var at = gameObject.Transform; at is not null; at = at.Parent)
        {
            if (_objects.ContainsKey(at.GameObject.Id))
            {
                return at.GameObject.Id;
            }
        }

        return null;
    }

    private static void AddObject(KeptObject made, JArray items, Dictionary<string, JObject> byId)
    {
        foreach (var item in made.Items)
        {
            var copy = (JObject)item.DeepClone();
            var id = copy.Value<string>("id")!;
            if (ReferenceEquals(item, made.Items[0]))
            {
                copy["parent"] = made.Place.Parent is { } parent && byId.ContainsKey(parent.ToString()) ? parent.ToString() : null;
            }

            if (byId.TryGetValue(id, out var there)) // came along with one above it that is kept too
            {
                there.Replace(copy);
            }
            else
            {
                items.Add(copy);
            }

            byId[id] = copy;
        }
    }

    /// <summary>
    /// What pointed at something that is gone with the game points at what it did before; in a list there is no "before", and it
    /// points at nothing. Returns the names of these members.
    /// </summary>
    private static List<string> PutBackReferences(JObject values, JObject? before, HashSet<string> references, HashSet<string> ids)
    {
        var lost = new List<string>();
        foreach (var value in values.DescendantsAndSelf().OfType<JValue>().Where(v => v.Value is string id && references.Contains(id) && !ids.Contains(id)).ToArray())
        {
            var member = value.Path.Split('.', '[')[0];
            for (JToken at = value; at.Parent is { } parent && !ReferenceEquals(at, values); at = parent)
            {
                member = at is JProperty property ? property.Name : member;
            }

            lost.Add(InspectableMember.Nicify(member.Length > 0 ? char.ToUpperInvariant(member[0]) + member[1..] : member));
            value.Replace(value.Parent is JProperty direct && ReferenceEquals(direct.Parent, values) && before?[direct.Name] is { } old ? old.DeepClone() : JValue.CreateNull());
        }

        return lost;
    }

    private KeptObject Write(GameObject gameObject)
    {
        var items = ((JArray)JObject.Parse(session.Serializer.SerializePrefab(gameObject))["gameObjects"]!).OfType<JObject>().ToArray();
        var depth = 0;
        for (var at = gameObject.Transform.Parent; at is not null; at = at.Parent)
        {
            depth++;
        }

        return new KeptObject(gameObject.Id, gameObject.Name, depth, items, KeptPlace.Of(gameObject.Transform), [.. items.SelectMany(i => References(i, gameObject.Scene))]);
    }

    private static KeptComponent Write(Component component)
    {
        var gameObject = component.GameObject;
        var type = ComponentRegistry.IdOf(component.GetType());
        var json = component is Transform ? [] : new JObject
        {
            ["type"] = type,
            ["id"] = component.Id.ToString(),
            ["enabled"] = component.Enabled,
            ["data"] = SceneSerializer.SerializeComponent(component),
        };
        return new KeptComponent(gameObject.Id, gameObject.Name, type, InspectableMember.Nicify(component.GetType().Name), json,
            component is Transform transform ? KeptPlace.Of(transform) : null, [.. References(json, gameObject.Scene)]);
    }

    /// <summary>The ids in saved values that are objects or components of the running game now.</summary>
    private static IEnumerable<string> References(JObject json, Scene scene)
    {
        var ids = json.Descendants().OfType<JValue>().Select(v => v.Value as string).Where(s => s is { Length: 36 } && Guid.TryParse(s, out _)).OfType<string>().ToHashSet();
        if (ids.Count == 0)
        {
            return [];
        }

        var present = scene.GameObjects.SelectMany(o => o.Components.Select(c => c.Id).Append(o.Id)).Select(id => id.ToString()).ToHashSet();
        return ids.Where(present.Contains);
    }

    private static (Guid Object, string Type) KeyOf(Component component) => (component.GameObject.Id, ComponentRegistry.IdOf(component.GetType()));

    private sealed record KeptComponent(Guid Object, string ObjectName, string Type, string Name, JObject Json, KeptPlace? Place, HashSet<string> References);

    private sealed record KeptObject(Guid Id, string Name, int Depth, JObject[] Items, KeptPlace Place, HashSet<string> References);

    /// <summary>Where an object was. Under the same parent its own numbers count; else its place in the world, as the parent is another one.</summary>
    private sealed record KeptPlace(Guid? Parent, Vector3 LocalPosition, Quaternion LocalRotation, Vector3 LocalScale, Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
        public static KeptPlace Of(Transform t) => new(t.Parent?.GameObject.Id, t.LocalPosition, t.LocalRotation, t.LocalScale, t.Position, t.Rotation, t.LossyScale);

        public void Give(Transform to)
        {
            if (to.Parent?.GameObject.Id == Parent)
            {
                (to.LocalPosition, to.LocalRotation, to.LocalScale) = (LocalPosition, LocalRotation, LocalScale);
                return;
            }

            var above = to.Parent?.LossyScale ?? Vector3.One;
            static float Divide(float value, float by) => by == 0f ? value : value / by;
            to.LocalScale = new Vector3(Divide(Scale.X, above.X), Divide(Scale.Y, above.Y), Divide(Scale.Z, above.Z));
            (to.Rotation, to.Position) = (Rotation, Position);
        }
    }
}
