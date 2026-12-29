// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine;

/// <summary>
/// The names of the 32 collision layers and which of them collide, for 2D and 3D alike. A project says it in its settings (Project Settings &gt;
/// Physics); scripts may change it while the game runs, from scene to scene, until it ends. Scenes keep a layer's number, never its name.
/// </summary>
public sealed class PhysicsLayers
{
    public const int Count = 32;

    private readonly string[] _names = new string[Count];
    private readonly uint[] _masks = new uint[Count]; // bit b of entry a: layers a and b collide

    public PhysicsLayers()
    {
        Array.Fill(_names, "");
        Array.Fill(_masks, uint.MaxValue);
        _names[0] = "Default";
    }

    /// <param name="names">By number; the first is Default unless it says something else.</param>
    /// <param name="ignored">Pairs of numbers that pass through each other.</param>
    public PhysicsLayers(IEnumerable<string> names, IEnumerable<(int A, int B)> ignored)
        : this()
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(ignored);
        foreach (var (name, i) in names.Take(Count).Select((n, i) => (n, i)).Where(n => !string.IsNullOrWhiteSpace(n.n)))
        {
            _names[i] = name.Trim();
        }

        foreach (var (a, b) in ignored)
        {
            Ignore(a, b);
        }
    }

    /// <summary>The names by number; empty for a layer without one.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <summary>Goes up with every change of what collides.</summary>
    public int Version { get; private set; }

    /// <summary>The number of a layer.</summary>
    /// <exception cref="ArgumentException">There is no layer of that name.</exception>
    public int this[string name]
    {
        get
        {
            var at = string.IsNullOrEmpty(name) ? -1 : Array.IndexOf(_names, name);
            return at >= 0 ? at : throw new ArgumentException($"There is no physics layer '{name}'. The project has: {string.Join(", ", _names.Where(n => n.Length > 0))}.", nameof(name));
        }
    }

    /// <summary>These layers as a mask, for queries.</summary>
    /// <exception cref="ArgumentException">There is no layer of one of the names.</exception>
    public uint Mask(params ReadOnlySpan<string> names)
    {
        var mask = 0u;
        foreach (var name in names)
        {
            mask |= 1u << this[name];
        }

        return mask;
    }

    public bool Collide(int a, int b) => (MaskOf(a) & (1u << b)) != 0;

    /// <summary>The layers a layer collides with, a bit for each.</summary>
    public uint MaskOf(int layer) => _masks[Checked(layer)];

    /// <summary>Lets two layers pass through each other, or collide again.</summary>
    public void Ignore(int a, int b, bool ignore = true)
    {
        var (bitA, bitB) = (1u << Checked(a), 1u << Checked(b));
        if (Collide(a, b) != ignore)
        {
            return;
        }

        _masks[a] = ignore ? _masks[a] & ~bitB : _masks[a] | bitB;
        _masks[b] = ignore ? _masks[b] & ~bitA : _masks[b] | bitA;
        Version++;
    }

    private static int Checked(int layer) => layer is >= 0 and < Count ? layer : throw new ArgumentOutOfRangeException(nameof(layer), layer, "A physics layer is a number from 0 to 31.");
}
