// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Box2D.NET;
using Borealise.Engine.ECS;
using Borealise.Engine.Mathematics;
using static Box2D.NET.B2Bodies;
using static Box2D.NET.B2Joints;
using static Box2D.NET.B2Contacts;
using static Box2D.NET.B2MathFunction;
using static Box2D.NET.B2Shapes;
using static Box2D.NET.B2Types;
using static Box2D.NET.B2Worlds;

namespace Borealise.Engine;

/// <summary>
/// The physics simulation of one scene: a Box2D world stepped after the components' FixedUpdate. Created by the first
/// physics component and torn down with the last one. When a GameObject's physics components or their settings change
/// it is marked dirty and its body is rebuilt at the next settled point (the next step, a query, or body access), never
/// half-way through a GameObject's teardown. Transforms are synchronised before (teleports, scale) and after (simulated
/// motion) each step, then collision and trigger callbacks are delivered.
/// </summary>
public sealed partial class PhysicsWorld2D : GameSystem
{
    private const int SubSteps = 4;
    private const float FarthestDrive = 2f; // units in one step; more is a jump to another place

    // Box2D.NET keeps worlds in a process-wide table; creating and destroying them is not thread-safe.
    private static readonly Lock WorldTable = new();

    private readonly Scene _scene;
    private readonly Dictionary<GameObject, Binding> _bindings = [];
    private readonly Dictionary<ShapeKey, Collider2D> _shapes = [];
    // How many of their shapes touch: a tilemap has many, and leaving one of them is not leaving the tilemap.
    private List<Obstacle2D>? _obstacles;
    private readonly Dictionary<Pair, int> _touching = [];
    private readonly Dictionary<Pair, int> _overlapping = [];
    private readonly Dictionary<(Pair Pair, bool Trigger), int> _rebuilt = []; // touched before a body was built again: do they still, in so many steps
    private readonly HashSet<GameObject> _dirty = [];
    private readonly Dictionary<GameObject, (Vector2 Velocity, float AngularVelocity)> _carried = [];
    private readonly Dictionary<Joint2D, B2JointId> _joints = [];
    private B2BodyId _ground;
    private bool _hasGround;
    private bool _flushing;
    private B2WorldId _world;
    private bool _hasWorld;
    private Vector2 _gravity = new(0f, -9.81f);

    private PhysicsWorld2D(Scene scene)
    {
        _scene = scene;
        scene.Unloaded += OnSceneUnloaded;
    }

    /// <summary>Runs after ECS systems with the default order, so systems can apply forces before the step.</summary>
    public override int Order => 1000;

    public Vector2 Gravity
    {
        get => _gravity;
        set
        {
            _gravity = value;
            if (_hasWorld)
            {
                b2World_SetGravity(_world, Rigidbody2D.Convert(value));
            }
        }
    }

    /// <summary>GameObjects with a physics body.</summary>
    public int BodyCount => _bindings.Count;

    /// <summary>Collider pairs touching (non-trigger contacts).</summary>
    public int ContactCount => _touching.Count;

    /// <summary>Collider pairs overlapping a trigger.</summary>
    public int TriggerOverlapCount => _overlapping.Count;

    public static PhysicsWorld2D For(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Systems.Get<PhysicsWorld2D>() is { } existing)
        {
            return existing;
        }

        var world = new PhysicsWorld2D(scene);
        scene.Systems.Add(world);
        return world;
    }

    public override void FixedUpdate(World world, float fixedDeltaTime)
    {
        foreach (var tiles in world.Pool<TilemapCollider2D>().Components)
        {
            tiles.FollowTileSet();
        }

        Flush();
        if (!_hasWorld)
        {
            return;
        }

        _obstacles = null;
        FollowLayers();
        SyncToPhysics(fixedDeltaTime);
        Join();
        BeginPlatforms(fixedDeltaTime);
        Core.Diagnostics.Profiler.Count("Physics bodies", _bindings.Count);
        b2World_Step(_world, fixedDeltaTime, SubSteps);
        SyncFromPhysics();
        DispatchEvents();
    }

    /// <summary>The boxes and circles that are in the way now, looked up once a step for all who ask. Not who walks by itself, nor what is moving loose.</summary>
    internal IReadOnlyList<Obstacle2D> Obstacles()
    {
        if (_obstacles is { } known && _dirty.Count == 0)
        {
            return known;
        }

        Flush();
        var found = new List<Obstacle2D>();
        foreach (var binding in _bindings.Values)
        {
            var loose = binding.Rigidbody is { BodyType: RigidbodyType2D.Dynamic };
            if (binding.Owner.GetComponent<Agent2D>() is not null || binding.Owner.GetComponent<CharacterController2D>() is not null || (loose && b2Body_IsValid(binding.Body) && Rigidbody2D.Convert(b2Body_GetLinearVelocity(binding.Body)).Magnitude > 0.2f))
            {
                continue;
            }

            foreach (var collider in binding.Colliders)
            {
                if (!collider.IsTrigger && Obstacle2D.Of(collider, loose) is { } obstacle)
                {
                    found.Add(obstacle);
                }
            }
        }

        return _obstacles = found;
    }

    /// <summary>A joint came, or went.</summary>
    internal static void Joined(Joint2D joint)
    {
        if (joint.GameObject is not { } owner || !owner.Scene.IsRunning)
        {
            return;
        }

        var world = For(owner.Scene);
        joint.Dirty = true;
        if (joint.IsActiveAndEnabled && !joint.IsDestroyed)
        {
            world._joints.TryAdd(joint, default);
        }
        else if (world._joints.Remove(joint, out var id) && world._hasWorld && b2Joint_IsValid(id))
        {
            b2DestroyJoint(id, true);
        }
    }

    /// <summary>Makes the joints that are new, changed, or went with a body that was built again.</summary>
    private void Join()
    {
        foreach (var (joint, id) in _joints.ToList())
        {
            if (joint.IsDestroyed || !joint.IsActiveAndEnabled)
            {
                _joints.Remove(joint);
                continue;
            }

            if (b2Joint_IsValid(id))
            {
                if (!joint.Dirty)
                {
                    continue;
                }

                b2DestroyJoint(id, true);
                _joints[joint] = default;
            }

            var body = joint.GetComponent<Rigidbody2D>();
            var other = joint.ConnectedBody;
            if (body is not { HasBody: true } || other is { HasBody: false } || other == body)
            {
                continue; // once there is something to tie
            }

            var anchor = At(body.GameObject, joint.Anchor);
            var end = other is not null ? At(other.GameObject, joint.ConnectedAnchor) : joint.ConnectedAnchor == Vector2.Zero ? joint.Rest?.End ?? anchor : joint.ConnectedAnchor;
            var first = other is not null ? other.Body : Ground();
            _joints[joint] = Create(joint, first, body.Body, end, anchor);
            joint.Dirty = false;
        }
    }

    private static Vector2 At(GameObject owner, Vector2 local) => (Vector2)owner.Transform.TransformPoint(new Vector3(local.X, local.Y, 0f));

    private B2BodyId Ground()
    {
        if (!_hasGround || !b2Body_IsValid(_ground))
        {
            var definition = b2DefaultBodyDef();
            _ground = b2CreateBody(_world, in definition);
            _hasGround = true;
        }

        return _ground;
    }

    private B2JointId Create(Joint2D joint, B2BodyId first, B2BodyId second, Vector2 end, Vector2 anchor)
    {
        static float Turned(B2BodyId body)
        {
            var rotation = b2Body_GetRotation(body);
            return b2Rot_GetAngle(in rotation);
        }

        // Both frames stand upright in the world when the joint is first made: the angle of a hinge is 0 as things were placed.
        joint.Rest ??= (Turned(second) - Turned(first), Vector2.Distance(end, anchor), end);
        var rest = joint.Rest.Value;
        static B2Transform Frame(B2BodyId body, Vector2 at, float upright)
        {
            var (position, rotation) = (Rigidbody2D.Convert(b2Body_GetPosition(body)), b2Body_GetRotation(body));
            var angle = -b2Rot_GetAngle(in rotation);
            var off = at - position;
            var (sin, cos) = MathF.SinCos(angle);
            return new B2Transform { p = Rigidbody2D.Convert(new Vector2((off.X * cos) - (off.Y * sin), (off.X * sin) + (off.Y * cos))), q = b2MakeRot(upright) };
        }

        var (apart, now) = (rest.Apart, Vector2.Distance(end, anchor));
        var (one, two) = (Frame(first, end, -Turned(first)), Frame(second, anchor, -Turned(first) - rest.Angle));
        if (joint is HingeJoint2D hinge)
        {
            var turn = b2DefaultRevoluteJointDef();
            (turn.@base.bodyIdA, turn.@base.bodyIdB, turn.@base.localFrameA, turn.@base.localFrameB, turn.@base.collideConnected) = (first, second, one, two, joint.EnableCollision);
            (turn.enableLimit, turn.lowerAngle, turn.upperAngle) = (hinge.UseLimits, Math.Min(hinge.LowerAngle, hinge.UpperAngle) * Mathf.Deg2Rad, Math.Max(hinge.LowerAngle, hinge.UpperAngle) * Mathf.Deg2Rad);
            (turn.enableMotor, turn.maxMotorTorque, turn.motorSpeed) = (hinge.MotorTorque > 0f, hinge.MotorTorque, hinge.MotorSpeed * Mathf.Deg2Rad);
            return b2CreateRevoluteJoint(_world, in turn);
        }

        var line = b2DefaultDistanceJointDef();
        (line.@base.bodyIdA, line.@base.bodyIdB, line.@base.localFrameA, line.@base.localFrameB, line.@base.collideConnected) = (first, second, one, two, joint.EnableCollision);
        line.enableSpring = true;
        if (joint is SpringJoint2D spring)
        {
            (line.length, line.hertz, line.dampingRatio) = (Math.Max(spring.Distance > 0f ? spring.Distance : apart, 0.01f), spring.Frequency, spring.DampingRatio);
        }
        else
        {
            var length = Math.Max(joint is RopeJoint2D { Length: > 0f } rope ? rope.Length : apart, 0.01f);
            (line.length, line.hertz, line.enableLimit, line.minLength, line.maxLength) = (Math.Min(Math.Max(now, 0.01f), length), 0f, true, 0f, length); // slack until it is tight
        }

        return b2CreateDistanceJoint(_world, in line);
    }

    /// <summary>Marks the body of a component's GameObject for rebuilding (no-op outside running scenes).</summary>
    internal static void Refresh(Component component)
    {
        if (component.GameObject is { } owner && owner.Scene.IsRunning)
        {
            var world = For(owner.Scene);
            world._dirty.Add(owner);
            world._dirty.Add(BodyOf(owner));
        }
    }

    /// <summary>
    /// A DontDestroyOnLoad object moved in from <paramref name="previous"/>: its body leaves that world (keeping its
    /// velocity) and is built in this scene's world.
    /// </summary>
    internal static void Moved(Component component, Scene previous)
    {
        var owner = component.GameObject;
        if (previous.Systems.Get<PhysicsWorld2D>() is { } old)
        {
            old._dirty.Remove(owner);
            if (old._bindings.Remove(owner, out var binding))
            {
                Restore(binding);
                if (binding.Rigidbody is not null && b2Body_IsValid(binding.Body))
                {
                    For(owner.Scene)._carried[owner] = (Rigidbody2D.Convert(b2Body_GetLinearVelocity(binding.Body)), b2Body_GetAngularVelocity(binding.Body) * Mathf.Rad2Deg);
                }

                old.DestroyBinding(binding);
            }
        }

        // Hosts move objects before the new scene starts: build the body at its first step either way.
        For(owner.Scene)._dirty.Add(owner);
        if (component is Joint2D joint)
        {
            previous.Systems.Get<PhysicsWorld2D>()?._joints.Remove(joint);
            For(owner.Scene)._joints.TryAdd(joint, default);
            joint.Dirty = true;
        }
    }

    /// <summary>Brings bodies up to date before a component reads or drives its body.</summary>
    internal static void Flush(Component component)
    {
        if (component.GameObject is { } owner && owner.Scene.IsRunning && owner.Scene.Systems.Get<PhysicsWorld2D>() is { } world)
        {
            world.Flush();
        }
    }

    /// <summary>Rebuilds every dirty body.</summary>
    public void Flush()
    {
        if (_flushing || _dirty.Count == 0)
        {
            return;
        }

        _flushing = true;
        try
        {
            while (_dirty.Count > 0)
            {
                var owner = _dirty.First();
                _dirty.Remove(owner);
                Rebuild(owner);
            }
        }
        finally
        {
            _flushing = false;
        }
    }

    private void Rebuild(GameObject owner)
    {
        var colliders = owner.IsDestroyed || !owner.ActiveInHierarchy
            ? []
            : CollidersOf(owner);
        if (!owner.IsDestroyed && BodyOf(owner) is var around && around != owner)
        {
            // Part of the body of an object around it, which has it already or gets it now.
            if (_bindings.GetValueOrDefault(around) is not { } whole || colliders.Exists(c => !whole.Colliders.Contains(c)))
            {
                _dirty.Add(around);
            }

            colliders = [];
        }

        (Vector2 Position, float Rotation)? place = null;
        Vector2? velocity = null;
        float angularVelocity = 0f;
        if (_bindings.Remove(owner, out var old))
        {
            if (old.Rigidbody is not null && b2Body_IsValid(old.Body))
            {
                velocity = Rigidbody2D.Convert(b2Body_GetLinearVelocity(old.Body));
                angularVelocity = b2Body_GetAngularVelocity(old.Body) * Mathf.Rad2Deg;
            }

            place = IsShown(old) ? (old.Position, old.Rotation) : null; // it is not where it is shown
            DestroyBinding(old, colliders);
            foreach (var part in old.Colliders)
            {
                if (part.GameObject != owner && Lives(part) && !colliders.Contains(part))
                {
                    _dirty.Add(part.GameObject); // on its own now
                }
            }
        }
        else if (_carried.Remove(owner, out var carried))
        {
            (velocity, angularVelocity) = carried;
        }

        var rigidbody = owner.IsDestroyed || !owner.ActiveInHierarchy ? null : owner.GetComponent<Rigidbody2D>();
        if (rigidbody is { IsActiveAndEnabled: false } or { IsDestroyed: true })
        {
            rigidbody = null;
        }

        if (rigidbody is null && colliders.Count == 0)
        {
            ReleaseWorldIfEmpty();
            return;
        }

        EnsureWorld();
        var transform = owner.Transform;
        var definition = b2DefaultBodyDef();
        var driven = rigidbody is null && owner.GetComponent<Door2D>() is { IsActiveAndEnabled: true }; // it moves by its transform, and pushes
        definition.type = rigidbody?.BodyType switch
        {
            null when driven => B2BodyType.b2_kinematicBody,
            RigidbodyType2D.Dynamic => B2BodyType.b2_dynamicBody,
            RigidbodyType2D.Kinematic => B2BodyType.b2_kinematicBody,
            _ => B2BodyType.b2_staticBody,
        };
        var (position, rotation) = place ?? ((Vector2)transform.Position, transform.Rotation2D);
        definition.position = Rigidbody2D.Convert(position);
        definition.rotation = b2MakeRot(rotation * Mathf.Deg2Rad);
        if (rigidbody is not null)
        {
            definition.linearVelocity = Rigidbody2D.Convert(velocity ?? rigidbody.InitialVelocity);
            definition.angularVelocity = (velocity is null ? rigidbody.InitialAngularVelocity : angularVelocity) * Mathf.Deg2Rad;
            definition.gravityScale = rigidbody.GravityScale;
            definition.linearDamping = rigidbody.LinearDamping;
            definition.angularDamping = rigidbody.AngularDamping;
            definition.motionLocks.angularZ = rigidbody.FixedRotation;
            definition.isBullet = rigidbody.Continuous;
        }

        var body = b2CreateBody(_world, in definition);
        var binding = new Binding(owner, body, rigidbody, colliders, position, rotation, (Vector2)transform.LossyScale)
        {
            Driven = driven || rigidbody is { BodyType: RigidbodyType2D.Kinematic },
            Parent = transform.Parent,
        };
        if (place is not null && old is not null)
        {
            (binding.Previous, binding.Shown) = (old.Previous, old.Shown);
        }

        foreach (var collider in colliders)
        {
            if (collider.GameObject != owner && _bindings.ContainsKey(collider.GameObject))
            {
                _dirty.Add(collider.GameObject); // gives up the body it had by itself
            }

            Build(binding, collider, PlaceIn(owner, collider));
        }

        if (rigidbody is not null)
        {
            rigidbody.Body = body;
            rigidbody.HasBody = true;
        }

        _bindings[owner] = binding;
    }

    /// <param name="kept">Colliders that are built again at once: what they touched is not left before it turns out that they do not touch it any more.</param>
    private void DestroyBinding(Binding binding, List<Collider2D>? kept = null)
    {
        foreach (var shape in binding.Shapes)
        {
            _shapes.Remove(Key(shape));
        }

        if (binding.Rigidbody is { } rigidbody)
        {
            rigidbody.HasBody = false;
        }

        if (b2Body_IsValid(binding.Body))
        {
            b2DestroyBody(binding.Body);
        }

        // Box2D reports no end events for removed shapes; synthesise exits for the other side.
        Leave(binding.Colliders.ToHashSet(), kept);
    }

    private void Leave(HashSet<Collider2D> gone, List<Collider2D>? kept)
    {
        bool Again(Pair pair, Dictionary<Pair, int> set)
        {
            var trigger = set == _overlapping;
            if ((gone.Contains(pair.A) && kept?.Contains(pair.A) != true) || (gone.Contains(pair.B) && kept?.Contains(pair.B) != true) || (pair.A.IsTrigger || pair.B.IsTrigger) != trigger)
            {
                _rebuilt.Remove((pair, trigger));
                return false;
            }

            (set[pair], _rebuilt[(pair, trigger)]) = (0, 2);
            return true;
        }

        foreach (var pair in _touching.Keys.Where(p => gone.Contains(p.A) || gone.Contains(p.B)).ToList())
        {
            if (Again(pair, _touching))
            {
                continue;
            }

            _touching.Remove(pair);
            CollisionExit(pair.A, pair.B);
        }

        foreach (var pair in _overlapping.Keys.Where(p => gone.Contains(p.A) || gone.Contains(p.B)).ToList())
        {
            if (Again(pair, _overlapping))
            {
                continue;
            }

            _overlapping.Remove(pair);
            TriggerExit(pair.A, pair.B);
        }
    }

    /// <summary>Every object is gone: free the Box2D world and detach, so a restarted scene starts clean.</summary>
    private void OnSceneUnloaded(Scene scene)
    {
        scene.Unloaded -= OnSceneUnloaded;
        _dirty.Clear();
        _carried.Clear();
        foreach (var binding in _bindings.Values)
        {
            if (binding.Rigidbody is { } rigidbody)
            {
                rigidbody.HasBody = false;
            }
        }

        _bindings.Clear();
        ReleaseWorldIfEmpty();
        scene.Systems.Remove(this);
    }

    private void EnsureWorld()
    {
        if (_hasWorld)
        {
            return;
        }

        var definition = b2DefaultWorldDef();
        definition.gravity = Rigidbody2D.Convert(_gravity);
        lock (WorldTable)
        {
            _world = b2CreateWorld(in definition);
        }

        b2World_SetPreSolveCallback(_world, _holds ??= Holds, null);
        _layersSeen = _scene.PhysicsLayers.Version;

        _hasWorld = true;
    }

    private void ReleaseWorldIfEmpty()
    {
        if (!_hasWorld || _bindings.Count > 0)
        {
            return;
        }

        lock (WorldTable)
        {
            b2DestroyWorld(_world);
        }

        _hasWorld = _hasGround = false;
        _shapes.Clear();
        _touching.Clear();
        _overlapping.Clear();
        _rebuilt.Clear();
        _platforms.Clear();
        _obstacles = null;
    }

    /// <summary>Applies transform changes made by game code: a kinematic body moves there over the step and pushes, others are teleported, scale changes rebuild it.</summary>
    private readonly List<Binding> _synced = [];

    private void SyncToPhysics(float step)
    {
        _synced.Clear();
        _synced.AddRange(_bindings.Values); // building one again changes the table
        foreach (var binding in _synced)
        {
            var transform = binding.Owner.Transform;
            if (transform.Parent != binding.Parent)
            {
                binding.Parent = transform.Parent;
                _dirty.Add(binding.Owner); // it may belong to another body now
            }

            if ((Vector2)transform.LossyScale != binding.Scale)
            {
                Rebuild(binding.Owner);
            }
            else if ((Vector2)transform.Position != binding.Position || transform.Rotation2D != binding.Rotation)
            {
                var target = new B2Transform { p = Rigidbody2D.Convert((Vector2)transform.Position), q = b2MakeRot(transform.Rotation2D * Mathf.Deg2Rad) };
                if (binding.Driven && !binding.Teleports && step > 0f && (binding.Drives || Vector2.Distance(binding.Position, (Vector2)transform.Position) <= FarthestDrive) && MathF.Abs(Mathf.DeltaAngle(binding.Rotation, transform.Rotation2D)) <= 90f)
                {
                    binding.Previous = (binding.Position, binding.Rotation);
                    binding.Before = (b2Body_GetLinearVelocity(binding.Body), b2Body_GetAngularVelocity(binding.Body));
                    b2Body_SetTargetTransform(binding.Body, in target, step, true);
                }
                else
                {
                    b2Body_SetTransform(binding.Body, target.p, target.q);
                }

                binding.Position = (Vector2)transform.Position;
                binding.Rotation = transform.Rotation2D;
            }

            (binding.Teleports, binding.Drives) = (false, false);
            FollowParts(binding);
        }

        _synced.Clear();
        Flush();
    }

    private void SyncFromPhysics()
    {
        foreach (var binding in _bindings.Values)
        {
            if (binding.Before is var (linear, angular))
            {
                // It is where its transform says; its own velocity goes on as it was.
                b2Body_SetLinearVelocity(binding.Body, linear);
                b2Body_SetAngularVelocity(binding.Body, angular);
                binding.Before = null;
                Arrived(binding);
                continue;
            }

            if (binding.Rigidbody is not { BodyType: not RigidbodyType2D.Static })
            {
                continue;
            }

            var transform = binding.Owner.Transform;
            var rotation = b2Body_GetRotation(binding.Body);
            transform.Position = new Vector3(Rigidbody2D.Convert(b2Body_GetPosition(binding.Body)), transform.Position.Z); // 2D physics keeps depth
            transform.Rotation2D = b2Rot_GetAngle(in rotation) * Mathf.Rad2Deg;

            // Store what the transform reports (after any parent conversion) so it is not mistaken for a teleport.
            binding.Previous = (binding.Position, binding.Rotation);
            binding.Position = (Vector2)transform.Position;
            binding.Rotation = transform.Rotation2D;
            Arrived(binding);
        }
    }

    private void DispatchEvents()
    {
        // Copy everything first: callbacks may add or remove bodies, which invalidates Box2D's event buffers.
        var events = new List<(bool Begin, bool Trigger, Collider2D A, Collider2D B, Vector2 Normal, Vector2 Point)>();
        var contacts = b2World_GetContactEvents(_world);
        for (var i = 0; i < contacts.beginCount; i++)
        {
            var e = contacts.beginEvents[i];
            if (Resolve(e.shapeIdA, e.shapeIdB) is var (a, b))
            {
                var normal = Vector2.Zero;
                var point = Vector2.Zero;
                if (b2Contact_IsValid(e.contactId))
                {
                    var manifold = b2Contact_GetData(e.contactId).manifold;
                    normal = Rigidbody2D.Convert(manifold.normal);
                    point = manifold.pointCount > 0 ? Rigidbody2D.Convert(manifold.points[0].point) : Vector2.Zero;
                }

                events.Add((true, false, a, b, normal, point));
            }
        }

        for (var i = 0; i < contacts.endCount; i++)
        {
            var e = contacts.endEvents[i];
            if (Resolve(e.shapeIdA, e.shapeIdB) is var (a, b))
            {
                events.Add((false, false, a, b, Vector2.Zero, Vector2.Zero));
            }
        }

        var sensors = b2World_GetSensorEvents(_world);
        for (var i = 0; i < sensors.beginCount; i++)
        {
            var e = sensors.beginEvents[i];
            if (Resolve(e.sensorShapeId, e.visitorShapeId) is var (a, b))
            {
                events.Add((true, true, a, b, Vector2.Zero, Vector2.Zero));
            }
        }

        for (var i = 0; i < sensors.endCount; i++)
        {
            var e = sensors.endEvents[i];
            if (Resolve(e.sensorShapeId, e.visitorShapeId) is var (a, b))
            {
                events.Add((false, true, a, b, Vector2.Zero, Vector2.Zero));
            }
        }

        foreach (var (begin, trigger, a, b, normal, point) in events)
        {
            if (begin && !(Lives(a) && Lives(b)))
            {
                continue; // switched off by somebody told before
            }

            var pair = new Pair(a, b);
            var set = trigger ? _overlapping : _touching;
            var shapes = set.GetValueOrDefault(pair) + (begin ? 1 : -1);
            if (shapes > 0)
            {
                set[pair] = shapes;
            }
            else if (!set.Remove(pair))
            {
                continue; // ended already, with a collider that went away
            }

            if (begin ? shapes != 1 : shapes != 0)
            {
                continue;
            }

            if (begin && _rebuilt.Remove((pair, trigger)))
            {
                continue; // it never let go
            }

            switch (begin, trigger)
            {
                case (true, false):
                    Tell<ICollisionHandler2D>(a, h => h.OnCollisionEnter2D(new Collision2D(a, b, normal, point)), "OnCollisionEnter2D");
                    Tell<ICollisionHandler2D>(b, h => h.OnCollisionEnter2D(new Collision2D(b, a, -normal, point)), "OnCollisionEnter2D");
                    break;
                case (false, false):
                    CollisionExit(a, b);
                    break;
                case (true, true):
                    Tell<ITriggerHandler2D>(a, h => h.OnTriggerEnter2D(b), "OnTriggerEnter2D");
                    Tell<ITriggerHandler2D>(b, h => h.OnTriggerEnter2D(a), "OnTriggerEnter2D");
                    break;
                default:
                    TriggerExit(a, b);
                    break;
            }
        }

        foreach (var ((pair, trigger), steps) in _rebuilt.ToList())
        {
            if (steps > 1)
            {
                _rebuilt[(pair, trigger)] = steps - 1;
                continue;
            }

            _rebuilt.Remove((pair, trigger));
            var set = trigger ? _overlapping : _touching;
            if (set.TryGetValue(pair, out var shapes) && shapes == 0)
            {
                set.Remove(pair);
                (trigger ? TriggerExit : (Action<Collider2D, Collider2D>)CollisionExit)(pair.A, pair.B);
            }
        }
    }

    private static bool Lives(Collider2D collider) => !collider.IsDestroyed && collider.IsActiveAndEnabled;

    private (Collider2D, Collider2D)? Resolve(B2ShapeId a, B2ShapeId b) =>
        _shapes.TryGetValue(Key(a), out var first) && _shapes.TryGetValue(Key(b), out var second) ? (first, second) : null;

    private void CollisionExit(Collider2D a, Collider2D b)
    {
        Tell<ICollisionHandler2D>(a, h => h.OnCollisionExit2D(new Collision2D(a, b, Vector2.Zero, Vector2.Zero)), "OnCollisionExit2D");
        Tell<ICollisionHandler2D>(b, h => h.OnCollisionExit2D(new Collision2D(b, a, Vector2.Zero, Vector2.Zero)), "OnCollisionExit2D");
    }

    private void TriggerExit(Collider2D a, Collider2D b)
    {
        Tell<ITriggerHandler2D>(a, h => h.OnTriggerExit2D(b), "OnTriggerExit2D");
        Tell<ITriggerHandler2D>(b, h => h.OnTriggerExit2D(a), "OnTriggerExit2D");
    }

    /// <summary>Tells the collider's own object, and the one of the body it is part of.</summary>
    private void Tell<T>(Collider2D collider, Action<T> callback, string name)
        where T : class
    {
        Dispatch(collider.GameObject, callback, name);
        if (collider.BodyObject is { } body && body != collider.GameObject)
        {
            Dispatch(body, callback, name);
        }
    }

    private void Dispatch<T>(GameObject target, Action<T> callback, string name)
        where T : class
    {
        if (target.IsDestroyed)
        {
            return;
        }

        foreach (var component in target.GetComponents<Component>().ToArray())
        {
            if (component is T handler && component.IsActiveAndEnabled)
            {
                _scene.InvokeCallback(component, _ => callback(handler), name);
            }
        }
    }

    private static ShapeKey Key(B2ShapeId id) => new(id.index1, id.world0, id.generation);

    private readonly record struct ShapeKey(int Index, ushort World, ushort Generation);

    /// <summary>Unordered pair of colliders.</summary>
    private readonly struct Pair(Collider2D a, Collider2D b) : IEquatable<Pair>
    {
        public Collider2D A { get; } = a;

        public Collider2D B { get; } = b;

        public bool Equals(Pair other) => (A == other.A && B == other.B) || (A == other.B && B == other.A);

        public override bool Equals(object? obj) => obj is Pair other && Equals(other);

        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(A) ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(B);
    }

    private sealed class Binding(GameObject owner, B2BodyId body, Rigidbody2D? rigidbody, List<Collider2D> colliders, Vector2 position, float rotation, Vector2 scale)
    {
        public GameObject Owner { get; } = owner;

        public B2BodyId Body { get; } = body;

        public Rigidbody2D? Rigidbody { get; } = rigidbody;

        public List<Collider2D> Colliders { get; } = colliders;

        public List<B2ShapeId> Shapes { get; } = [];

        /// <summary>Where the physics has it.</summary>
        public Vector2 Position { get; set; } = position;

        public float Rotation { get; set; } = rotation;

        public Vector2 Scale { get; } = scale;

        /// <summary>Where it was a step before.</summary>
        public (Vector2 Position, float Rotation) Previous { get; set; } = (position, rotation);

        /// <summary>Where its transform was put to show it, between the two; null while that is where it is.</summary>
        public (Vector2 Position, float Rotation)? Shown { get; set; }

        /// <summary>The game moved it between two steps: it stays where it was put.</summary>
        public bool Moved { get; set; }

        public Transform? Parent { get; set; }

        /// <summary>Where the colliders of its children lie.</summary>
        public Dictionary<Collider2D, Placement2D> Parts { get; } = [];

        /// <summary>The next change of its transform is no jump however far.</summary>
        public bool Drives { get; set; }

        /// <summary>A change of its transform moves it over the next step.</summary>
        public bool Driven { get; init; }

        /// <summary>The next change of its transform is a jump however short.</summary>
        public bool Teleports { get; set; }

        /// <summary>Its own velocity, while it is moved to where its transform is.</summary>
        public (B2Vec2 Linear, float Angular)? Before { get; set; }
    }
}
