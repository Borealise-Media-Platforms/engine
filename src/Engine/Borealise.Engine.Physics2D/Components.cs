// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Box2D.NET;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using static Box2D.NET.B2Bodies;
using static Box2D.NET.B2Geometries;
using static Box2D.NET.B2Shapes;

namespace Borealise.Engine;

public enum RigidbodyType2D
{
    /// <summary>Moved by forces, gravity and collisions.</summary>
    Dynamic,

    /// <summary>Moved only by its velocity or by setting the transform; pushes dynamic bodies, ignores forces.</summary>
    Kinematic,

    /// <summary>Never moves (walls, floors).</summary>
    Static,
}

public enum ForceMode2D
{
    /// <summary>Continuous force in newtons, applied over the next step.</summary>
    Force,

    /// <summary>Instant change of momentum.</summary>
    Impulse,
}

/// <summary>
/// Puts the GameObject under physics control. Its colliders, with <see cref="ChildColliders"/> also those of its children, give it its shape
/// and mass (density × area). After each fixed step the body's position and rotation are written to the transform; setting the transform
/// teleports the body.
/// </summary>
[ComponentId("Borealise.Engine.Rigidbody2D")]
public sealed class Rigidbody2D : Component, IGivesWay
{
    private RigidbodyType2D? _own; // what it was before somebody else moves it

    private RigidbodyType2D _bodyType;
    private float _gravityScale = 1f;
    private float _linearDamping;
    private float _angularDamping;
    private bool _fixedRotation;
    private bool _continuous;
    private bool _childColliders = true;
    private Vector2 _velocity;
    private float _angularVelocity;

    [SerializeField]
    public RigidbodyType2D BodyType { get => _bodyType; set => Set(ref _bodyType, value); }

    bool IGivesWay.GivesWay
    {
        get => _own is not null;
        set
        {
            if (value && _own is null)
            {
                (_own, BodyType) = (BodyType, RigidbodyType2D.Kinematic);
                Velocity = default;
            }
            else if (!value && _own is { } own)
            {
                (_own, BodyType) = (null, own);
            }
        }
    }

    [SerializeField]
    public float GravityScale { get => _gravityScale; set => Live(ref _gravityScale, value, b => b2Body_SetGravityScale(b, _gravityScale)); }

    [SerializeField]
    public float LinearDamping { get => _linearDamping; set => Live(ref _linearDamping, Math.Max(0f, value), b => b2Body_SetLinearDamping(b, _linearDamping)); }

    [SerializeField]
    public float AngularDamping { get => _angularDamping; set => Live(ref _angularDamping, Math.Max(0f, value), b => b2Body_SetAngularDamping(b, _angularDamping)); }

    /// <summary>Prevents rotation from collisions and torque (characters).</summary>
    [SerializeField]
    public bool FixedRotation { get => _fixedRotation; set => Live(ref _fixedRotation, value, b => b2Body_SetMotionLocks(b, new B2MotionLocks { angularZ = _fixedRotation })); }

    /// <summary>Continuous collision against other dynamic bodies, for fast projectiles (costs more).</summary>
    [SerializeField]
    public bool Continuous { get => _continuous; set => Live(ref _continuous, value, b => b2Body_SetBullet(b, _continuous)); }

    /// <summary>The colliders of its children belong to it and move with it: a sword in a hand. Off: they stand still, each on its own.</summary>
    [SerializeField]
    [WhenNotSaved(false)]
    public bool ChildColliders { get => _childColliders; set => Set(ref _childColliders, value); }

    /// <summary>
    /// Shown between the last two steps of the physics, so it moves evenly on a screen of any speed, one step late at most. In Update the
    /// transform is where it is shown; <see cref="Position"/> is where it is.
    /// </summary>
    [SerializeField]
    [WhenNotSaved(false)]
    public bool SmoothMotion { get; set; } = true;

    /// <summary>Where the body really is, also while <see cref="SmoothMotion"/> shows it a little behind.</summary>
    public Vector2 Position => PhysicsWorld2D.PlaceOf(this).Position;

    /// <summary>How the body is really turned, in degrees.</summary>
    public float Rotation => PhysicsWorld2D.PlaceOf(this).Rotation;

    internal bool Smooth => SmoothMotion && _own is null; // what somebody else moves is smooth already

    /// <summary>Linear velocity in units per second. Before the scene runs, sets the initial velocity.</summary>
    public Vector2 Velocity
    {
        get => Bound ? Convert(b2Body_GetLinearVelocity(Body)) : _velocity;
        set
        {
            _velocity = value;
            if (Bound)
            {
                b2Body_SetLinearVelocity(Body, Convert(value));
            }
        }
    }

    /// <summary>Angular velocity in degrees per second (counter-clockwise).</summary>
    public float AngularVelocity
    {
        get => Bound ? b2Body_GetAngularVelocity(Body) * Mathf.Rad2Deg : _angularVelocity;
        set
        {
            _angularVelocity = value;
            if (Bound)
            {
                b2Body_SetAngularVelocity(Body, value * Mathf.Deg2Rad);
            }
        }
    }

    /// <summary>Mass computed from the colliders' density and area; 0 while the body does not exist.</summary>
    public float Mass => Bound ? b2Body_GetMass(Body) : 0f;

    internal Vector2 InitialVelocity => _velocity;

    internal float InitialAngularVelocity => _angularVelocity;

    internal B2BodyId Body { get; set; }

    internal bool HasBody { get; set; }

    public void AddForce(Vector2 force, ForceMode2D mode = ForceMode2D.Force)
    {
        if (!Bound || _bodyType != RigidbodyType2D.Dynamic)
        {
            return;
        }

        if (mode == ForceMode2D.Force)
        {
            b2Body_ApplyForceToCenter(Body, Convert(force), true);
        }
        else
        {
            b2Body_ApplyLinearImpulseToCenter(Body, Convert(force), true);
        }
    }

    /// <summary>Torque in newton-metres, counter-clockwise.</summary>
    public void AddTorque(float torque)
    {
        if (Bound && _bodyType == RigidbodyType2D.Dynamic)
        {
            b2Body_ApplyTorque(Body, torque, true);
        }
    }

    /// <summary>
    /// Puts the body somewhere else at once, past whatever is between. Setting the transform of a <see cref="RigidbodyType2D.Kinematic"/> body
    /// a little further moves it there instead, over the next step: it pushes and carries what is in its way.
    /// </summary>
    public void Teleport(Vector2 position)
    {
        Transform.Position = new Vector3(position, Transform.Position.Z);
        PhysicsWorld2D.Teleported(this);
    }

    /// <summary>
    /// Moves a <see cref="RigidbodyType2D.Kinematic"/> body there over the next step, however far that is: it pushes and carries what is in
    /// its way. Every step a little, from FixedUpdate, makes a lift.
    /// </summary>
    public void MoveTo(Vector2 position)
    {
        Transform.Position = new Vector3(position, Transform.Position.Z);
        PhysicsWorld2D.Driving(this);
    }

    /// <summary>Falls through the platforms that hold from one side only (<see cref="Collider2D.OneWay"/>) for that long.</summary>
    public void DropThrough(float seconds = 0.3f)
    {
        DropsFor = seconds;
        if (Bound)
        {
            b2Body_SetAwake(Body, true); // who rests is not asked about
        }
    }

    /// <summary>Whether a collider of its object touches something solid on these layers (<see cref="Physics2D.Mask"/>).</summary>
    public bool IsTouching(uint layerMask = uint.MaxValue) => PhysicsWorld2D.Touches(this, layerMask);

    internal float DropsFor { get; set; }

    public override void OnEnable() => PhysicsWorld2D.Refresh(this);

    public override void OnDisable() => PhysicsWorld2D.Refresh(this);

    public override void OnDestroy() => PhysicsWorld2D.Refresh(this);

    protected override void OnMovedToScene(Scene previous) => PhysicsWorld2D.Moved(this, previous);

    /// <summary>Changes the body as it is: it keeps its forces and what it touches.</summary>
    private void Live<T>(ref T field, T value, Action<B2BodyId> change)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        if (!HasBody)
        {
            PhysicsWorld2D.Refresh(this);
            return;
        }

        change(Body);
        b2Body_SetAwake(Body, true);
    }

    /// <summary>Applies pending component changes first, so the body reflects them.</summary>
    private bool Bound
    {
        get
        {
            PhysicsWorld2D.Flush(this);
            return HasBody;
        }
    }

    internal static B2Vec2 Convert(Vector2 v) => new(v.X, v.Y);

    internal static Vector2 Convert(B2Vec2 v) => new(v.X, v.Y);

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return; // a script that says it every frame must not cost the body its contacts
        }

        field = value;
        PhysicsWorld2D.Refresh(this);
    }
}

/// <summary>Shape of a GameObject for collisions. It is part of the <see cref="Rigidbody2D"/> on its GameObject or on one around it (<see cref="Rigidbody2D.ChildColliders"/>); without one it is static.</summary>
public abstract class Collider2D : Component, IOutlined2D
{
    private bool _isTrigger;
    private Vector2 _offset;
    private float _density = 1f;
    private float _friction = 0.6f;
    private float _bounciness;
    private int _layer;
    private bool _oneWay;

    /// <summary>Detects overlaps (OnTriggerEnter2D/Exit2D) without colliding.</summary>
    [SerializeField]
    public bool IsTrigger { get => _isTrigger; set => Set(ref _isTrigger, value); }

    /// <summary>Center relative to the GameObject, in local units.</summary>
    [SerializeField]
    public Vector2 Offset { get => _offset; set => Set(ref _offset, value); }

    [SerializeField]
    public float Density { get => _density; set => Live(ref _density, Math.Max(0f, value), s => b2Shape_SetDensity(s, _density, true)); }

    [SerializeField]
    public float Friction { get => _friction; set => Live(ref _friction, Math.Max(0f, value), s => b2Shape_SetFriction(s, _friction)); }

    /// <summary>0 = no bounce, 1 = perfectly elastic.</summary>
    [SerializeField]
    public float Bounciness { get => _bounciness; set => Live(ref _bounciness, Math.Clamp(value, 0f, 1f), s => b2Shape_SetRestitution(s, _bounciness)); }

    /// <summary>What it collides with: the layers and which of them pass through each other are in Project Settings &gt; Physics. Layer 0 is Default.</summary>
    [SerializeField]
    [PhysicsLayer]
    public int Layer { get => _layer; set => Live(ref _layer, Math.Clamp(value, 0, PhysicsLayers.Count - 1), Filter); }

    /// <summary>A platform: holds what comes from its top (the object's own up) and lets through what comes from below or the sides. See <see cref="Rigidbody2D.DropThrough"/>.</summary>
    [SerializeField]
    public bool OneWay { get => _oneWay; set => Set(ref _oneWay, value); }

    /// <summary>What it touches now, triggers not counted, into a list that is emptied first.</summary>
    public void Contacts(List<Collider2D> into) => PhysicsWorld2D.ContactsOf(this, into);

    /// <summary>The body it is part of; null when it stands by itself.</summary>
    public Rigidbody2D? AttachedRigidbody => PhysicsWorld2D.BodyOf(GameObject).GetComponent<Rigidbody2D>() is { IsActiveAndEnabled: true } body ? body : null;

    /// <summary>The object whose body it was last built into.</summary>
    internal GameObject? BodyObject { get; set; }

    public override void OnEnable() => PhysicsWorld2D.Refresh(this);

    public override void OnDisable() => PhysicsWorld2D.Refresh(this);

    public override void OnDestroy() => PhysicsWorld2D.Refresh(this);

    protected override void OnMovedToScene(Scene previous) => PhysicsWorld2D.Moved(this, previous);

    /// <summary>The shape a <see cref="ShadowCaster2D"/> takes; a trigger has none.</summary>
    public IEnumerable<IReadOnlyList<Vector2>> Outlines2D() => _isTrigger ? [] : Shape2D();

    /// <summary>Closed lines in local units, counter-clockwise.</summary>
    private protected virtual IEnumerable<IReadOnlyList<Vector2>> Shape2D() => [];

    internal abstract IEnumerable<B2ShapeId> CreateShapes(B2BodyId body, B2ShapeDef definition, Placement2D place);

    internal B2ShapeDef CreateDefinition()
    {
        var definition = B2Types.b2DefaultShapeDef();
        definition.density = _density;
        definition.material.friction = _friction;
        definition.material.restitution = _bounciness;
        definition.isSensor = _isTrigger;
        definition.enableSensorEvents = true; // non-sensor shapes must opt in to be seen by triggers
        definition.enableContactEvents = true;
        definition.enablePreSolveEvents = _oneWay && !_isTrigger;
        definition.filter = FilterNow();
        return definition;
    }

    /// <summary>Gives a shape the filter of its layer, when that is another one than it has.</summary>
    internal void Filter(B2ShapeId shape)
    {
        var filter = FilterNow();
        var has = b2Shape_GetFilter(shape);
        if (has.categoryBits != filter.categoryBits || has.maskBits != filter.maskBits)
        {
            b2Shape_SetFilter(shape, in filter);
        }
    }

    // The upper half is no layer: it lets queries find what collides with nothing.
    private B2Filter FilterNow() => new() { categoryBits = 1ul << _layer, maskBits = GameObject.Scene.PhysicsLayers.MaskOf(_layer) | 0xFFFF_FFFF_0000_0000ul };

    private void Live<T>(ref T field, T value, Action<B2ShapeId> change)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        if (!PhysicsWorld2D.Change(this, change))
        {
            PhysicsWorld2D.Refresh(this);
        }
    }

    protected void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return; // a script that says it every frame must not cost the body its contacts
        }

        field = value;
        PhysicsWorld2D.Refresh(this);
    }
}

/// <summary>A solid rectangle that others bump into. With a Rigidbody 2D on the object it moves, without one it stays put, as a wall or a floor does.</summary>
[ComponentId("Borealise.Engine.BoxCollider2D")]
public sealed class BoxCollider2D : Collider2D
{
    private Vector2 _size = Vector2.One;

    /// <summary>Width and height in local units (scaled by the transform).</summary>
    [SerializeField]
    public Vector2 Size { get => _size; set => Set(ref _size, new Vector2(Math.Max(0.001f, value.X), Math.Max(0.001f, value.Y))); }

    private protected override IEnumerable<IReadOnlyList<Vector2>> Shape2D()
    {
        var half = _size * 0.5f;
        return [[Offset - half, Offset + new Vector2(half.X, -half.Y), Offset + half, Offset + new Vector2(-half.X, half.Y)]];
    }

    internal override IEnumerable<B2ShapeId> CreateShapes(B2BodyId body, B2ShapeDef definition, Placement2D place)
    {
        var scale = place.Scale;
        var box = b2MakeOffsetBox(_size.X * MathF.Abs(scale.X) * 0.5f, _size.Y * MathF.Abs(scale.Y) * 0.5f, place.At(Offset), B2MathFunction.b2MakeRot(place.Angle));
        return [b2CreatePolygonShape(body, in definition, in box)];
    }
}

/// <summary>A solid circle that others bump into and that rolls: balls, wheels, coins. With a Rigidbody 2D on the object it moves, without one it stays put.</summary>
[ComponentId("Borealise.Engine.CircleCollider2D")]
public sealed class CircleCollider2D : Collider2D
{
    private float _radius = 0.5f;

    /// <summary>Radius in local units (scaled by the larger axis of the transform's scale).</summary>
    [SerializeField]
    public float Radius { get => _radius; set => Set(ref _radius, Math.Max(0.001f, value)); }

    private protected override IEnumerable<IReadOnlyList<Vector2>> Shape2D()
    {
        // Round in the world however the object is stretched, as the physics has it.
        var scale = Vector2.Abs((Vector2)Transform.LossyScale);
        var larger = MathF.Max(scale.X, scale.Y);
        var radius = new Vector2(scale.X > 0f ? _radius * larger / scale.X : 0f, scale.Y > 0f ? _radius * larger / scale.Y : 0f);
        const int Corners = 24;
        return [[.. Enumerable.Range(0, Corners).Select(i => MathF.Tau * i / Corners).Select(a => Offset + new Vector2(MathF.Cos(a) * radius.X, MathF.Sin(a) * radius.Y))]];
    }

    internal override IEnumerable<B2ShapeId> CreateShapes(B2BodyId body, B2ShapeDef definition, Placement2D place)
    {
        var scale = place.Scale;
        var circle = new B2Circle { center = place.At(Offset), radius = _radius * Math.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y)) };
        return [b2CreateCircleShape(body, in definition, in circle)];
    }
}

/// <summary>
/// A solid shape with round ends, along its longer side. The best one for somebody who walks: it does not catch on edges and slides off
/// corners. With a Rigidbody 2D on the object it moves.
/// </summary>
[ComponentId("Borealise.Engine.CapsuleCollider2D")]
public sealed class CapsuleCollider2D : Collider2D
{
    private Vector2 _size = new(0.8f, 1.8f);

    /// <summary>Width and height in local units (scaled by the transform), the round ends included.</summary>
    [SerializeField]
    public Vector2 Size { get => _size; set => Set(ref _size, new Vector2(Math.Max(0.001f, value.X), Math.Max(0.001f, value.Y))); }

    private protected override IEnumerable<IReadOnlyList<Vector2>> Shape2D()
    {
        var scale = Vector2.Abs((Vector2)Transform.LossyScale);
        if (scale.X <= 0f || scale.Y <= 0f)
        {
            return [];
        }

        var (end, radius) = Ends(scale);
        const int Corners = 24;
        return [[.. Enumerable.Range(0, Corners).Select(i => MathF.Tau * (i + 0.5f) / Corners).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a))).Select(d =>
        {
            var at = (d * radius) + (end * (end.X > 0f ? MathF.Sign(d.X) : MathF.Sign(d.Y)));
            return Offset + new Vector2(at.X / scale.X, at.Y / scale.Y);
        })]];
    }

    internal override IEnumerable<B2ShapeId> CreateShapes(B2BodyId body, B2ShapeDef definition, Placement2D place)
    {
        var (end, radius) = Ends(Vector2.Abs(place.Scale));
        var middle = Rigidbody2D.Convert(place.At(Offset));
        if (end == Vector2.Zero)
        {
            var circle = new B2Circle { center = Rigidbody2D.Convert(middle), radius = radius };
            return [b2CreateCircleShape(body, in definition, in circle)];
        }

        end = Vector2.Rotate(end, place.Angle * Mathf.Rad2Deg);
        var capsule = new B2Capsule { center1 = Rigidbody2D.Convert(middle - end), center2 = Rigidbody2D.Convert(middle + end), radius = radius };
        return [b2CreateCapsuleShape(body, in definition, in capsule)];
    }

    /// <summary>The middles of its round ends in the world, and how round they are, if its object were at a place.</summary>
    internal (Vector2 A, Vector2 B, float Radius) Around(Vector2 at)
    {
        var scale = (Vector2)Transform.LossyScale;
        var (end, radius) = Ends(Vector2.Abs(scale));
        var (middle, turned) = (at + Vector2.Rotate(Vector2.Scale(Offset, scale), Transform.Rotation2D), Vector2.Rotate(end, Transform.Rotation2D));
        return (middle - turned, middle + turned, radius);
    }

    /// <summary>From its middle to the middle of one round end, and how round that is, in units of the world.</summary>
    private (Vector2 End, float Radius) Ends(Vector2 scale)
    {
        var half = Vector2.Scale(_size, scale) * 0.5f;
        var radius = MathF.Min(half.X, half.Y);
        var end = new Vector2(half.X - radius, half.Y - radius);
        return (end.Magnitude < 0.006f ? Vector2.Zero : end, radius); // Box2D takes ends that close for one point
    }
}

/// <summary>
/// A solid shape of any corners, for what is neither a box nor round: slopes, rocks, ships. Its corners are a list of
/// points in Properties. It may bend inwards; its edges must not cross.
/// </summary>
[ComponentId("Borealise.Engine.PolygonCollider2D")]
public sealed class PolygonCollider2D : Collider2D
{
    private Vector2[] _points = [new(0f, 0.5f), new(-0.5f, 0.1f), new(-0.3f, -0.5f), new(0.3f, -0.5f), new(0.5f, 0.1f)];

    /// <summary>The corners one after the other, in local units, either way around.</summary>
    [SerializeField]
    public Vector2[] Points { get => _points; set => Set(ref _points, value ?? []); }

    private protected override IEnumerable<IReadOnlyList<Vector2>> Shape2D() =>
        PolygonShapes2D.Solid(_points) is { Count: > 2 } solid ? [[.. solid.Select(p => p + Offset)]] : [];

    internal override IEnumerable<B2ShapeId> CreateShapes(B2BodyId body, B2ShapeDef definition, Placement2D place)
    {
        var shapes = new List<B2ShapeId>();
        foreach (var part in PolygonShapes2D.Parts(_points))
        {
            var hull = B2Hulls.b2ComputeHull([.. part.Select(p => place.At(p + Offset))], part.Count);
            if (hull.count > 2)
            {
                var polygon = b2MakePolygon(in hull, 0f);
                shapes.Add(b2CreatePolygonShape(body, in definition, in polygon));
            }
        }

        return shapes;
    }
}

/// <summary>
/// Collides with the painted cells of the <see cref="Tilemap"/> on the same GameObject. Each row's contiguous run of
/// solid cells becomes one box, so characters slide along floors without catching on tile seams. A tile set gives tiles other
/// shapes (<see cref="TileShape"/>), turned as the tile is painted. Rebuilt whenever the tilemap changes.
/// </summary>
[ComponentId("Borealise.Engine.TilemapCollider2D")]
public sealed class TilemapCollider2D : Collider2D, IOutlined2D
{
    private Tilemap? _tilemap;
    private TileSet? _shapesFrom; // the tile set the shapes were made of
    private IReadOnlyList<int> _ignoredTiles = [];

    /// <summary>Sheet indices that do not collide (decoration, background).</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public IReadOnlyList<int> IgnoredTiles
    {
        get => _ignoredTiles;
        set
        {
            if (value is null || !value.SequenceEqual(_ignoredTiles))
            {
                Set(ref _ignoredTiles, [.. value ?? []]);
            }
        }
    }

    IReadOnlyList<int> IOutlined2D.LeftOutTiles => _ignoredTiles;

    private protected override IEnumerable<IReadOnlyList<Vector2>> Shape2D()
    {
        var cell = GameObject.GetComponent<Tilemap>()?.CellSize ?? Vector2.One;
        return Outlines().Select(loop => (IReadOnlyList<Vector2>)[.. loop.Select(p => Vector2.Scale(p, cell) + Offset)]);
    }

    public override void OnEnable()
    {
        _tilemap = GameObject.GetComponent<Tilemap>();
        if (_tilemap is not null)
        {
            _tilemap.Changed += OnTilesChanged;
        }

        base.OnEnable();
    }

    public override void OnDisable()
    {
        if (_tilemap is not null)
        {
            _tilemap.Changed -= OnTilesChanged;
        }

        base.OnDisable();
    }

    /// <summary>The solid part of a cell, counter-clockwise, in cells from its bottom-left corner; empty when nothing of it is solid. Of several the first.</summary>
    public IReadOnlyList<Vector2> ShapeAt(int x, int y) => ShapesAt(x, y).FirstOrDefault() ?? [];

    /// <summary>Every solid part of a cell, as <see cref="ShapeAt"/> has the first.</summary>
    public IEnumerable<IReadOnlyList<Vector2>> ShapesAt(int x, int y) =>
        GameObject.GetComponent<Tilemap>() is { } map && map.GetCell(x, y) is { Tile: >= 0 } cell && !_ignoredTiles.Contains(cell.Tile) ? map.Tiles.Info(cell.Tile).Outlines(cell.Turn) : [];

    /// <summary>The tile somebody touches: of a contact or a ray that ends on this collider, a little behind the point.</summary>
    public TileCell? TileAt(Vector2 point, Vector2 normal)
    {
        if (GameObject.GetComponent<Tilemap>() is not { } map)
        {
            return null;
        }

        var size = Vector2.Scale(map.CellSize, Vector2.Abs((Vector2)Transform.LossyScale));
        return map.CellAt(point - (normal.Normalized * (0.1f * MathF.Min(size.X, size.Y)))) ?? map.CellAt(point);
    }

    /// <summary>Solid cells with a shape of their own.</summary>
    internal IEnumerable<(int X, int Y, IReadOnlyList<Vector2> Shape)> Shaped()
    {
        if (GameObject.GetComponent<Tilemap>() is not { Tiles: { IsAllFull: false } tiles } map)
        {
            yield break;
        }

        var ignored = _ignoredTiles.ToHashSet();
        foreach (var cell in map.EnumerateTiles())
        {
            if (!ignored.Contains(cell.Tile) && tiles.Info(cell.Tile) is { Shape: not (TileShape.Full or TileShape.None) } info)
            {
                foreach (var part in info.Outlines(cell.Turn))
                {
                    yield return (cell.X, cell.Y, part);
                }
            }
        }
    }

    /// <summary>Boxes in cells: (x, y, width) per run of solid tiles in a row, those with a shape of their own not counted.</summary>
    public IReadOnlyList<(int X, int Y, int Width)> SolidRuns()
    {
        var tilemap = GameObject.GetComponent<Tilemap>();
        if (tilemap is null)
        {
            return [];
        }

        var ignored = _ignoredTiles.ToHashSet();
        ignored.UnionWith(tilemap.Tiles.Tiles.Where(t => t.Shape != TileShape.Full).Select(t => t.Tile));
        var runs = new List<(int X, int Y, int Width)>();
        foreach (var row in tilemap.EnumerateTiles().Where(c => !ignored.Contains(c.Tile)).GroupBy(c => c.Y).OrderBy(g => g.Key))
        {
            var xs = row.Select(c => c.X).Order().ToList();
            var start = xs[0];
            for (var i = 1; i <= xs.Count; i++)
            {
                if (i == xs.Count || xs[i] != xs[i - 1] + 1)
                {
                    runs.Add((start, row.Key, xs[i - 1] - start + 1));
                    if (i < xs.Count)
                    {
                        start = xs[i];
                    }
                }
            }
        }

        return runs;
    }

    /// <summary>
    /// The edges of the solid tiles as closed loops, in cells, the solid side on the left: counter-clockwise around
    /// tiles, clockwise around holes, without corners in straight lines.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> Outlines()
    {
        var full = new TileInfo().Outline();
        return TileOutlines.Around(SolidRuns().SelectMany(r => Enumerable.Range(r.X, r.Width).Select(x => (x, r.Y, full))).Concat(Shaped()));
    }

    /// <summary>
    /// Smooth outlines, so that nothing catches where one tile meets the next, on walls neither; inside them a core of boxes a
    /// little smaller than the tiles, which pushes out what got in. Triggers and dynamic bodies are plain boxes: an outline has
    /// no inside to be in and no mass. A map of <see cref="Collider2D.OneWay"/> platforms is boxes too: each row is one, without seams.
    /// </summary>
    internal override IEnumerable<B2ShapeId> CreateShapes(B2BodyId body, B2ShapeDef definition, Placement2D place)
    {
        const float Inset = 0.2f;
        var scale = place.Scale;
        var outlined = !IsTrigger && !OneWay && AttachedRigidbody is not { BodyType: RigidbodyType2D.Dynamic };
        _shapesFrom = GameObject.GetComponent<Tilemap>()?.Tiles;
        var cell = GameObject.GetComponent<Tilemap>()?.CellSize ?? Vector2.One;
        var shapes = new List<B2ShapeId>();
        foreach (var (x, y, width) in SolidRuns())
        {
            var center = At(new Vector2(x + (width * 0.5f), y + 0.5f));
            var box = b2MakeOffsetBox((width - (outlined ? 2f * Inset : 0f)) * cell.X * MathF.Abs(scale.X) * 0.5f, (1f - (outlined ? 2f * Inset : 0f)) * cell.Y * MathF.Abs(scale.Y) * 0.5f, center, B2MathFunction.b2MakeRot(place.Angle));
            shapes.Add(b2CreatePolygonShape(body, in definition, in box));
        }

        B2Vec2 At(Vector2 point) => place.At(Vector2.Scale(point, cell) + Offset);
        foreach (var (x, y, shape) in Shaped())
        {
            foreach (var part in TileOutlines.Convex(shape))
            {
                // The core is the part drawn in towards its middle.
                var middle = part.Aggregate(Vector2.Zero, (sum, p) => sum + p) / part.Count;
                var hull = B2Hulls.b2ComputeHull([.. part.Select(p => At(new Vector2(x, y) + (outlined ? middle + ((p - middle) * (1f - (2f * Inset))) : p)))], part.Count);
                if (hull.count > 2)
                {
                    var polygon = b2MakePolygon(in hull, 0f);
                    shapes.Add(b2CreatePolygonShape(body, in definition, in polygon));
                }
            }
        }

        foreach (var corners in outlined ? Outlines() : [])
        {
            var loop = corners.ToList();
            if (loop.Count == 3)
            {
                loop.Add((loop[2] + loop[0]) * 0.5f); // a chain has 4 points at least
            }

            var chain = B2Types.b2DefaultChainDef();
            chain.points = [.. loop.Select(At)];
            if (scale.X * scale.Y < 0f)
            {
                Array.Reverse(chain.points); // mirrored: the solid side stays on the left
            }

            (chain.count, chain.isLoop, chain.enableSensorEvents) = (chain.points.Length, true, true);
            (chain.materials, chain.materialCount) = ([definition.material], 1);
            var id = b2CreateChain(body, in chain);
            var segments = new B2ShapeId[b2Chain_GetSegmentCount(id)];
            b2Chain_GetSegments(id, segments, segments.Length);
            shapes.AddRange(segments);
        }

        return shapes;
    }

    /// <summary>The tile set's file was read again: its shapes may be others now.</summary>
    internal void FollowTileSet()
    {
        if (_shapesFrom is { } from && _tilemap is { } map && !ReferenceEquals(map.Tiles, from))
        {
            PhysicsWorld2D.Refresh(this);
        }
    }

    private void OnTilesChanged(Tilemap tilemap) => PhysicsWorld2D.Refresh(this);
}

/// <summary>Contact between two non-trigger colliders, as seen from one side.</summary>
/// <param name="Collider">The receiving side's collider.</param>
/// <param name="Other">The collider it touches.</param>
/// <param name="Normal">Contact normal pointing from <paramref name="Collider"/> towards <paramref name="Other"/>; zero on exit.</param>
/// <param name="Point">A world-space contact point; zero on exit.</param>
public sealed record Collision2D(Collider2D Collider, Collider2D Other, Vector2 Normal, Vector2 Point)
{
    public GameObject GameObject => Other.GameObject;

    public Rigidbody2D? Rigidbody => Other.AttachedRigidbody;

    /// <summary>The tile it touches, when <see cref="Other"/> is a tilemap; null on exit.</summary>
    public TileCell? Tile => Normal == Vector2.Zero ? null : (Other as TilemapCollider2D)?.TileAt(Point, -Normal);

    /// <summary>Whether it touches a tile that has a tag in its tile set.</summary>
    public bool HasTag(string tag) => Tile is { } tile && Other.GetComponent<Tilemap>()!.Tiles.HasTag(tile.Tile, tag);
}

/// <summary>Implement on a component to receive collisions of colliders on its GameObject. Called after the physics step.</summary>
public interface ICollisionHandler2D
{
    void OnCollisionEnter2D(Collision2D collision)
    {
    }

    void OnCollisionExit2D(Collision2D collision)
    {
    }
}

/// <summary>Implement on a component to receive trigger overlaps involving colliders on its GameObject.</summary>
public interface ITriggerHandler2D
{
    void OnTriggerEnter2D(Collider2D other)
    {
    }

    void OnTriggerExit2D(Collider2D other)
    {
    }
}

/// <summary>What a ray or a moved shape hit. Of a shape the distance is how far it got.</summary>
public sealed record RaycastHit2D(Collider2D Collider, Vector2 Point, Vector2 Normal, float Distance)
{
    /// <summary>The tile it hit, when that is a tilemap.</summary>
    public TileCell? Tile => (Collider as TilemapCollider2D)?.TileAt(Point, Normal);

    /// <summary>Whether it hit a tile that has a tag in its tile set.</summary>
    public bool HasTag(string tag) => Tile is { } tile && Collider.GetComponent<Tilemap>()!.Tiles.HasTag(tile.Tile, tag);
}

/// <summary>Physics queries and settings for the scene whose callbacks are running.</summary>
public static class Physics2D
{
    /// <summary>Default (0, -9.81).</summary>
    public static Vector2 Gravity
    {
        get => PhysicsWorld2D.For(SceneManager.ActiveScene).Gravity;
        set => PhysicsWorld2D.For(SceneManager.ActiveScene).Gravity = value;
    }

    /// <summary>Closest non-trigger collider along the ray, or null. A collider containing the origin is ignored, so a character can cast from inside its own collider.</summary>
    /// <param name="layerMask">Only these layers (<see cref="Mask"/>).</param>
    /// <param name="triggers">Finds triggers too.</param>
    public static RaycastHit2D? Raycast(Vector2 origin, Vector2 direction, float distance = 1000f, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Now.Raycast(origin, direction, distance, layerMask, triggers);

    /// <summary>Everything along a ray, the closest first; each collider once.</summary>
    public static IReadOnlyList<RaycastHit2D> RaycastAll(Vector2 origin, Vector2 direction, float distance = 1000f, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Now.RaycastAll(origin, direction, distance, layerMask, triggers);

    /// <summary>What a circle moved that way hits first, or null. What it stands in at the start is ignored.</summary>
    public static RaycastHit2D? CircleCast(Vector2 origin, float radius, Vector2 direction, float distance = 1000f, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Now.CircleCast(origin, radius, direction, distance, layerMask, triggers);

    /// <summary>What a box moved that way hits first, or null. What it stands in at the start is ignored.</summary>
    /// <param name="angle">How the box is turned, in degrees.</param>
    public static RaycastHit2D? BoxCast(Vector2 origin, Vector2 size, float angle, Vector2 direction, float distance = 1000f, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Now.BoxCast(origin, size, angle, direction, distance, layerMask, triggers);

    /// <summary>Everything in a circle: an explosion, what somebody notices.</summary>
    public static IReadOnlyList<Collider2D> OverlapCircle(Vector2 center, float radius, uint layerMask = uint.MaxValue, bool triggers = false)
    {
        var found = new List<Collider2D>();
        Now.OverlapCircle(center, radius, found, layerMask, triggers);
        return found;
    }

    /// <summary>Everything in a circle, into a list that is emptied first: for every frame, without garbage.</summary>
    public static void OverlapCircle(Vector2 center, float radius, List<Collider2D> into, uint layerMask = uint.MaxValue, bool triggers = false) => Now.OverlapCircle(center, radius, into, layerMask, triggers);

    /// <summary>Everything in a box.</summary>
    /// <param name="angle">How the box is turned, in degrees.</param>
    public static IReadOnlyList<Collider2D> OverlapBox(Vector2 center, Vector2 size, float angle = 0f, uint layerMask = uint.MaxValue, bool triggers = false)
    {
        var found = new List<Collider2D>();
        Now.OverlapBox(center, size, angle, found, layerMask, triggers);
        return found;
    }

    /// <summary>Everything in a box, into a list that is emptied first.</summary>
    public static void OverlapBox(Vector2 center, Vector2 size, float angle, List<Collider2D> into, uint layerMask = uint.MaxValue, bool triggers = false) => Now.OverlapBox(center, size, angle, into, layerMask, triggers);

    /// <summary>Everything at a point.</summary>
    public static IReadOnlyList<Collider2D> OverlapPoint(Vector2 point, uint layerMask = uint.MaxValue, bool triggers = false) => OverlapCircle(point, 0f, layerMask, triggers);

    /// <summary>Layers by their names, for the queries: <c>Physics2D.Mask("Ground", "Crates")</c>.</summary>
    /// <exception cref="ArgumentException">The project has no layer of one of the names.</exception>
    public static uint Mask(params ReadOnlySpan<string> layers) => SceneManager.ActiveScene.PhysicsLayers.Mask(layers);

    /// <summary>Lets two layers pass through each other, or collide again, until the game ends.</summary>
    public static void IgnoreLayerCollision(int a, int b, bool ignore = true) => SceneManager.ActiveScene.PhysicsLayers.Ignore(a, b, ignore);

    private static PhysicsWorld2D Now => PhysicsWorld2D.For(SceneManager.ActiveScene);
}

public static class Physics2DComponents
{
    public static Scenes.ComponentRegistry Register(Scenes.ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return registry.Register<Rigidbody2D>().Register<BoxCollider2D>().Register<CircleCollider2D>().Register<CapsuleCollider2D>().Register<PolygonCollider2D>().Register<TilemapCollider2D>()
            .Register<HingeJoint2D>().Register<RopeJoint2D>().Register<SpringJoint2D>().Register<Agent2D>().Register<MovingPlatform2D>().Register<CharacterController2D>().Register<Walker2D>().Register<Ladder2D>()
            .Register<Door2D>().Register<Trigger2D>().Register<Pickup2D>().Register<Inventory2D>();
    }
}

/// <summary>The "physics.2d" engine module: registers the 2D rigidbody and collider components; each scene starts its physics world on first use.</summary>
public sealed class Physics2DModule : Scenes.IEngineModule, Scenes.IDiagnosticsIntegration
{
    public string Id => "physics.2d";

    public void Register(Scenes.ComponentRegistry components) => Physics2DComponents.Register(components);

    public IEnumerable<Diagnostics.IMetricsProvider> CreateMetricsProviders(Func<Scene?> scene) => [new Physics2DMetrics(scene)];

    /// <summary>Bodies and colliders of the running scene's 2D physics.</summary>
    private sealed class Physics2DMetrics(Func<Scene?> scene) : Diagnostics.IMetricsProvider
    {
        public string Name => "Physics2D";

        public void Collect(Diagnostics.MetricsSnapshot metrics)
        {
            if (scene() is not { } current)
            {
                return;
            }

            metrics.Set(Diagnostics.Metrics.PhysicsBodies, current.Systems.Get<PhysicsWorld2D>()?.BodyCount ?? 0);
            metrics.Set(Diagnostics.Metrics.PhysicsColliders, current.World.Pool<BoxCollider2D>().Components.Length
                + current.World.Pool<CircleCollider2D>().Components.Length + current.World.Pool<CapsuleCollider2D>().Components.Length + current.World.Pool<PolygonCollider2D>().Components.Length + current.World.Pool<TilemapCollider2D>().Components.Length);
        }
    }
}

/// <summary>Where a collider's own space lies in the space of its body.</summary>
/// <param name="Offset">Of its object from the body's.</param>
/// <param name="Angle">In radians.</param>
/// <param name="Scale">Negative where the object is mirrored: that moves an offset to the other side.</param>
internal readonly record struct Placement2D(Vector2 Offset, float Angle, Vector2 Scale)
{
    public B2Vec2 At(Vector2 local)
    {
        var (at, (sin, cos)) = (Vector2.Scale(local, Scale), MathF.SinCos(Angle));
        return new B2Vec2(Offset.X + (at.X * cos) - (at.Y * sin), Offset.Y + (at.X * sin) + (at.Y * cos));
    }

    public bool IsNear(Placement2D other) => Vector2.Distance(Offset, other.Offset) < 1e-4f && MathF.Abs(Mathf.DeltaAngle(Angle * Mathf.Rad2Deg, other.Angle * Mathf.Rad2Deg)) < 0.01f && Vector2.Distance(Scale, other.Scale) < 1e-4f;
}
