// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>A question the game asked the physics a moment ago, for the editor to draw.</summary>
/// <param name="Size">Of the box, or the circle's width and height; zero for a ray.</param>
/// <param name="Angle">Of the box, in degrees.</param>
/// <param name="Way">How far it was moved; zero when it only asked what is there.</param>
/// <param name="Length">How much of the way it got.</param>
/// <param name="Found">Something was there.</param>
public readonly record struct PhysicsQuery2D(Vector2 Origin, Vector2 Size, float Angle, bool IsCircle, Vector2 Way, float Length, bool Found)
{
    /// <summary>The steps of the physics since then.</summary>
    public int Age { get; init; }
}

/// <summary>What the game asked, kept for a moment while somebody looks.</summary>
public sealed partial class PhysicsWorld2D
{
    /// <summary>For how many steps a question is kept.</summary>
    public const int QueriesStay = 12;

    private const int MostQueries = 512;
    private readonly List<PhysicsQuery2D> _asked = [];
    private bool _keepsQueries;

    /// <summary>Whether questions are kept in <see cref="Queries"/>. Off in games.</summary>
    public bool KeepsQueries
    {
        get => _keepsQueries;
        set
        {
            _keepsQueries = value;
            if (!value)
            {
                _asked.Clear();
            }
        }
    }

    /// <summary>The questions of the last steps, the oldest first. They stay while the game is paused.</summary>
    public IReadOnlyList<PhysicsQuery2D> Queries => _asked;

    private RaycastHit2D? Asked(RaycastHit2D? hit, Vector2 origin, Vector2 size, float angle, bool isCircle, Vector2 direction, float distance)
    {
        if (_keepsQueries)
        {
            var way = direction.Normalized * MathF.Max(0f, Math.Min(distance, Farthest));
            Remember(new PhysicsQuery2D(origin, size, angle, isCircle, way, hit?.Distance ?? way.Magnitude, hit is not null));
        }

        return hit;
    }

    private void Remember(PhysicsQuery2D query)
    {
        if (_asked.Count >= MostQueries)
        {
            _asked.RemoveRange(0, MostQueries / 4);
        }

        _asked.Add(query);
    }

    private void AgeQueries()
    {
        for (var i = 0; i < _asked.Count; i++)
        {
            _asked[i] = _asked[i] with { Age = _asked[i].Age + 1 };
        }

        _asked.RemoveAll(static q => q.Age > QueriesStay);
    }
}
