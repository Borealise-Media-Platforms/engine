// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>Something a <see cref="Trigger2D"/> turns on and off. A door opens; implement it on a component of your own for a lamp or a trap.</summary>
public interface ISwitched
{
    void Switch(bool isOn);
}

/// <summary>What a <see cref="Trigger2D"/> does when somebody has left it, or comes again.</summary>
public enum TriggerMode2D
{
    /// <summary>On while somebody is there: a pressure plate.</summary>
    WhileInside,

    /// <summary>On for good from the first time.</summary>
    StaysOn,

    /// <summary>On and off in turns, each time somebody comes.</summary>
    Toggles,
}

/// <summary>
/// A door: slides or turns between shut and open, with its colliders. Put it on the group with the door's parts, where the door is shut. A
/// <see cref="Trigger2D"/> opens it, or code.
/// </summary>
[ComponentId("Borealise.Engine.Door2D")]
public sealed class Door2D : Component, ISwitched, IGivesWay
{
    private Vector3 _shut;
    private float _shutAngle, _open, _closeIn;
    private bool _moved;

    /// <summary>How far it slides to be open, in its parent's units.</summary>
    [SerializeField]
    public Vector2 Slide { get; set; } = new(0f, 2f);

    /// <summary>How far it turns to be open, in degrees; around the object's own position, so put that at the hinge.</summary>
    [SerializeField]
    public float Turn { get; set; }

    /// <summary>How long opening takes.</summary>
    [SerializeField]
    public float Seconds { get; set; } = 0.4f;

    /// <summary>Closes by itself after so many seconds; 0 leaves it open.</summary>
    [SerializeField]
    public float CloseAfter { get; set; }

    [SerializeField]
    public bool StartsOpen { get; set; }

    /// <summary>Open, or opening.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>It has started to open or to close.</summary>
    public event Action<Door2D>? Changed;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    public void Open() => Switch(true);

    public void Close() => Switch(false);

    public void Toggle() => Switch(!IsOpen);

    public void Switch(bool isOn)
    {
        _closeIn = CloseAfter;
        if (IsOpen == isOn)
        {
            return;
        }

        IsOpen = isOn;
        Changed?.Invoke(this);
    }

    public override void Awake()
    {
        (_shut, _shutAngle) = (Transform.LocalPosition, Transform.LocalRotation2D);
        if (StartsOpen)
        {
            (IsOpen, _open, _closeIn) = (true, 1f, CloseAfter);
            Place();
        }
    }

    public override void FixedUpdate()
    {
        if (_moved)
        {
            return;
        }

        var to = IsOpen ? 1f : 0f;
        if (_open != to)
        {
            var step = Seconds > 0f ? Time.DeltaTime / Seconds : 1f;
            _open = Math.Clamp(_open + (IsOpen ? step : -step), 0f, 1f);
            Place();
        }
        else if (IsOpen && CloseAfter > 0f && (_closeIn -= Time.DeltaTime) <= 0f)
        {
            Close();
        }
    }

    private void Place()
    {
        var eased = _open * _open * (3f - (2f * _open)); // slow at both ends
        Transform.LocalPosition = _shut + (Vector3)(Slide * eased);
        Transform.LocalRotation2D = _shutAngle + (Turn * eased);
    }
}

/// <summary>
/// A button, a pressure plate, or just a place: when somebody comes, it turns its targets on. A target with a <see cref="Door2D"/> (or another
/// <see cref="ISwitched"/>) is switched, any other object is shown or hidden. Needs a collider with Is Trigger on the same object.
/// </summary>
[ComponentId("Borealise.Engine.Trigger2D")]
public sealed class Trigger2D : Component, ITriggerHandler2D
{
    private readonly List<GameObject> _inside = [];

    /// <summary>What it turns on and off; empty: the object it is on, for a door that opens by itself.</summary>
    [SerializeField]
    public GameObject[] Targets { get; set; } = [];

    [SerializeField]
    public TriggerMode2D Mode { get; set; }

    /// <summary>Only this object sets it off, the player for example; without one, anything with a body that moves.</summary>
    [SerializeField]
    public GameObject? Only { get; set; }

    /// <summary>Works only for who has picked this up (<see cref="Pickup2D"/>), a key for example.</summary>
    [SerializeField]
    public string Needs { get; set; } = "";

    /// <summary>Takes away what it needs when it goes on.</summary>
    [SerializeField]
    public bool UsesItUp { get; set; }

    /// <summary>Turns its targets off instead of on, and on instead of off.</summary>
    [SerializeField]
    public bool Reversed { get; set; }

    public bool IsOn { get; private set; }

    /// <summary>It has gone on or off.</summary>
    public event Action<Trigger2D>? Switched;

    public void OnTriggerEnter2D(Collider2D other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var who = Visitor2D.Of(other);
        if (who is null || (Only is not null && Only != who))
        {
            return;
        }

        var first = _inside.TrueForAll(o => o.IsDestroyed);
        if (Needs.Length > 0 && !(first && IsOn && Mode == TriggerMode2D.StaysOn))
        {
            var bag = who.GetComponent<Inventory2D>();
            if (bag is null || (UsesItUp && first ? !bag.Take(Needs) : bag.Count(Needs) == 0))
            {
                return;
            }
        }

        _inside.Add(who); // once per collider: somebody made of two leaves with the second
        if (first)
        {
            Set(Mode != TriggerMode2D.Toggles || !IsOn);
        }
    }

    public void OnTriggerExit2D(Collider2D other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _inside.Remove(other.AttachedRigidbody?.GameObject ?? other.GameObject);
        _inside.RemoveAll(o => o.IsDestroyed);
        if (_inside.Count == 0 && Mode == TriggerMode2D.WhileInside)
        {
            Set(false);
        }
    }

    private void Set(bool on)
    {
        if (IsOn == on)
        {
            return;
        }

        IsOn = on;
        foreach (var target in Targets.Length > 0 ? Targets : [GameObject])
        {
            if (target is not { IsDestroyed: false })
            {
                continue; // gone, or an entry left empty
            }

            ISwitched[] parts = [.. target.GetComponents<Component>().OfType<ISwitched>()];
            foreach (var part in parts)
            {
                part.Switch(on != Reversed);
            }

            if (parts.Length == 0 && target != GameObject)
            {
                target.SetActive(on != Reversed);
            }
        }

        Switched?.Invoke(this);
    }
}

/// <summary>
/// A coin, a key, a heart: who touches it has it in its <see cref="Inventory2D"/>, and it is gone. Needs a collider with Is Trigger on the same object.
/// </summary>
[ComponentId("Borealise.Engine.Pickup2D")]
public sealed class Pickup2D : Component, ITriggerHandler2D
{
    private bool _taken;

    /// <summary>What it is, for counting and for what a <see cref="Trigger2D"/> needs.</summary>
    [SerializeField]
    public string Item { get; set; } = "coin";

    [SerializeField]
    public int Amount { get; set; } = 1;

    /// <summary>Only this object can take it; without one, whatever has an <see cref="Inventory2D"/>.</summary>
    [SerializeField]
    public GameObject? Only { get; set; }

    /// <summary>Somebody took it: who. For a sound or a score.</summary>
    public event Action<GameObject>? Taken;

    public void OnTriggerEnter2D(Collider2D other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (_taken || Visitor2D.Of(other) is not { } who || (Only is not null && Only != who))
        {
            return;
        }

        var bag = who.GetComponent<Inventory2D>() ?? (Only is null ? null : who.AddComponent<Inventory2D>());
        if (bag is null)
        {
            return; // an enemy or a crate
        }

        _taken = true; // two colliders in one step take it once
        bag.Add(Item, Amount);
        Taken?.Invoke(who);
        GameObject.Destroy();
    }
}

/// <summary>What somebody has picked up. Put it on the player.</summary>
[ComponentId("Borealise.Engine.Inventory2D")]
public sealed class Inventory2D : Component
{
    private readonly Dictionary<string, int> _items = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, int> Items => _items;

    /// <summary>There is more or less of an item: which, and how many now.</summary>
    public event Action<string, int>? Changed;

    public int Count(string item) => _items.GetValueOrDefault(item);

    public void Add(string item, int amount = 1)
    {
        _items[item] = Math.Max(0, Count(item) + amount);
        Changed?.Invoke(item, _items[item]);
    }

    /// <summary>Takes so many away; false, and nothing is taken, when there are not enough.</summary>
    public bool Take(string item, int amount = 1)
    {
        if (Count(item) < amount)
        {
            return false;
        }

        Add(item, -amount);
        return true;
    }
}

internal static class Visitor2D
{
    /// <summary>Who came with this collider: the object with the body, when that is one that moves.</summary>
    public static GameObject? Of(Collider2D collider) =>
        !collider.IsTrigger && collider.AttachedRigidbody is { BodyType: not RigidbodyType2D.Static } body ? body.GameObject : null;
}
