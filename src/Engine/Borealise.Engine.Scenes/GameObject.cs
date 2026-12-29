// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.ECS;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>
/// Named object in a <see cref="Scene"/>: an ECS entity plus its components. Every GameObject has a
/// <see cref="Transform"/>. Create through <see cref="Scene.CreateGameObject"/>.
/// </summary>
public sealed class GameObject
{
    // Weak, as the types of the game are unloaded when it is compiled again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, Type[]> RequiredBy = [];

    private readonly List<Component> _components = [];
    private bool _activeSelf = true;

    internal GameObject(Scene scene, string name, Guid id, Entity entity)
    {
        Scene = scene;
        Name = name;
        Id = id;
        Entity = entity;
        Transform = new Transform { Id = id, GameObject = this };
    }

    /// <summary>Stable identity, persisted in scene files. The Transform shares this id.</summary>
    public Guid Id { get; internal set; }

    /// <summary>The components the game itself brings: its scripts, without what is in the engine.</summary>
    public IEnumerable<Component> Scripts => Components.Where(c => c.GetType().Assembly.GetName().Name?.StartsWith("Borealise.Engine", StringComparison.Ordinal) != true);

    public string Name { get; set; }

    /// <summary>
    /// The prefab this object is a copy of, on the copy's root; none for others. Set by the editor, which keeps copies in step
    /// with their prefab. It changes nothing in a running game.
    /// </summary>
    public AssetRef Prefab { get; set; }

    /// <summary>
    /// Which object of a prefab this one was made from: the id it has in the prefab's file, by the prefab's GUID. A prefab inside a
    /// prefab gives one for each. Kept by the editor for copies of prefabs, so a renamed or moved object is still the same one.
    /// It changes nothing in a running game.
    /// </summary>
    public IReadOnlyDictionary<Guid, Guid> PrefabSources { get; set; } = Component.NoSources;

    /// <summary>
    /// Its children belong together: in the editor's Scene view a click on any of them selects this object, a double-click goes
    /// inside. Set by the editor's Group. It changes nothing in a running game.
    /// </summary>
    public bool IsGroup { get; set; }

    /// <summary>The scene this object is in; changes when <see cref="DontDestroyOnLoad"/> carries it into a newly loaded scene.</summary>
    public Scene Scene { get; internal set; }

    /// <summary>ECS handle, for adding struct components and querying from systems.</summary>
    public Entity Entity { get; internal set; }

    public Transform Transform { get; }

    public bool IsDestroyed { get; internal set; }

    /// <summary>Set by <see cref="DontDestroyOnLoad"/>: the object (a root) survives <see cref="SceneManager.LoadScene(string)"/>.</summary>
    public bool PersistsAcrossLoads { get; internal set; }

    public bool ActiveSelf => _activeSelf;

    public bool ActiveInHierarchy => _activeSelf && (Transform.Parent?.GameObject.ActiveInHierarchy ?? true);

    /// <summary>All components in attach order, starting with the Transform.</summary>
    public IReadOnlyList<Component> Components => _components;

    internal List<Component> ComponentList => _components;

    public void SetActive(bool active)
    {
        if (_activeSelf == active)
        {
            return;
        }

        _activeSelf = active;
        Scene.SyncHierarchyLifecycle(this);
    }

    public T AddComponent<T>()
        where T : Component, new()
    {
        AddRequired(typeof(T));
        return (T)AddComponent(new T());
    }

    /// <exception cref="InvalidOperationException">A component of the same type is already attached.</exception>
    public Component AddComponent(Type componentType)
    {
        ArgumentNullException.ThrowIfNull(componentType);
        if (!typeof(Component).IsAssignableFrom(componentType) || componentType.IsAbstract || componentType == typeof(Transform))
        {
            throw new ArgumentException($"{componentType.Name} is not an instantiable component type.", nameof(componentType));
        }

        AddRequired(componentType);
        var component = (Component?)Activator.CreateInstance(componentType)
            ?? throw new InvalidOperationException($"Could not create {componentType.Name}.");
        return AddComponent(component);
    }

    /// <summary>What the component does not work without (<see cref="RequireComponentAttribute"/>), before it, so that it is there in its Awake.</summary>
    private void AddRequired(Type componentType)
    {
        foreach (var required in RequiredBy.GetValue(componentType, static t => [.. t.GetCustomAttributes(typeof(RequireComponentAttribute), true).Select(a => ((RequireComponentAttribute)a).Component)]))
        {
            if (required != componentType && !_components.Exists(c => !c.IsDestroyed && required.IsInstanceOfType(c)))
            {
                AddComponent(required);
            }
        }
    }

    /// <summary>First component assignable to <typeparamref name="T"/> (class or interface), or null.</summary>
    public T? GetComponent<T>()
        where T : class
    {
        foreach (var component in _components)
        {
            if (component is T match && !component.IsDestroyed)
            {
                return match;
            }
        }

        return null;
    }

    public bool TryGetComponent<T>(out T component)
        where T : class
    {
        component = GetComponent<T>()!;
        return component is not null;
    }

    public IEnumerable<T> GetComponents<T>()
        where T : class => _components.Where(c => !c.IsDestroyed).OfType<T>();

    /// <summary>Depth-first search of this object and its descendants.</summary>
    public T? GetComponentInChildren<T>()
        where T : class
    {
        if (GetComponent<T>() is { } own)
        {
            return own;
        }

        foreach (var child in Transform.Children)
        {
            if (child.GameObject.GetComponentInChildren<T>() is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Moves a component up (negative) or down among the object's own; the Transform stays first. False when it is already at that end.</summary>
    /// <exception cref="ArgumentException">The component is another object's, or the Transform.</exception>
    public bool MoveComponent(Component component, int by)
    {
        ArgumentNullException.ThrowIfNull(component);
        var at = _components.IndexOf(component);
        if (at < 1)
        {
            throw new ArgumentException($"'{Name}' has no such component to move.", nameof(component));
        }

        var to = Math.Clamp(at + by, 1, _components.Count - 1);
        if (to == at)
        {
            return false;
        }

        _components.RemoveAt(at);
        _components.Insert(to, component);
        return true;
    }

    /// <summary>Destroys this object and its children at the end of the frame (immediately in edit mode).</summary>
    public void Destroy() => Scene.Destroy(this);

    /// <summary>Destroys it after so many seconds of the game, also when it is switched off by then: a spark, a bullet that hit nothing.</summary>
    public void Destroy(float seconds) => Scene.Destroy(this, seconds);

    /// <summary>
    /// Keeps this object and its children when a new scene is loaded: they move into the new scene with their state
    /// (no second Awake or OnEnable), like Unity's DontDestroyOnLoad. Only root objects can persist; for a child this
    /// logs a warning and does nothing.
    /// </summary>
    public void DontDestroyOnLoad() => Scene.DontDestroyOnLoad(this);

    public override string ToString() => $"GameObject '{Name}'";

    internal Component AddComponent(Component component, Guid? id = null)
    {
        ObjectDisposedException.ThrowIf(IsDestroyed, this);
        var type = component.GetType();
        if (component is not MissingComponent && _components.Any(c => c.GetType() == type && !c.IsDestroyed))
        {
            throw new InvalidOperationException($"'{Name}' already has a {type.Name}. A GameObject holds at most one component of each type.");
        }

        component.Id = id ?? Guid.NewGuid();
        component.GameObject = this;
        _components.Add(component);
        Scene.RegisterComponent(component);
        return component;
    }

    internal void AttachTransform() => _components.Insert(0, Transform);

    internal void RemoveComponent(Component component) => _components.Remove(component);
}
