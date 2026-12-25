// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using Borealise.Engine.Galaxy;
using Borealise.Engine.Galaxy.Replication;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>
/// A field or property of a script that is the same for everybody in the <see cref="Room"/>. Whoever owns the object changes it, the
/// others get it. The object needs a <see cref="SharedObject"/>.
/// <code>[Shared(nameof(HealthChanged))] public int Health = 3;</code>
/// </summary>
/// <param name="changed">A method without parameters to call when somebody else's change arrives.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class SharedAttribute(string changed = "") : Attribute
{
    public string Changed { get; } = changed;
}

/// <summary>
/// The object is the same one for everybody in the <see cref="Room"/>: it stands where its owner's computer says, and fields marked with
/// <see cref="SharedAttribute"/> have the owner's values. What stands in the scene belongs to the host, what somebody made with
/// <see cref="Room.Spawn"/> to them. Alone everything is yours.
/// </summary>
[ComponentId("Borealise.Engine.SharedObject")]
public sealed class SharedObject : Component
{
    private const int SendsPerSecond = 20, Reminders = 3;
    private static readonly long SendEvery = Stopwatch.Frequency / SendsPerSecond;
    private static readonly long Began = Stopwatch.GetTimestamp();
    private readonly SnapshotInterpolator _way = new();
    private readonly List<Component> _held = [];
    private List<SharedMember>? _members;
    private byte[] _sent = [];
    private byte _number, _seen;
    private bool _anySeen;
    private int _reminders;
    private long _sentAt;
    private bool _follows;

    [SerializeField]
    public bool SharePosition { get; set; } = true;

    [SerializeField]
    public bool ShareRotation { get; set; } = true;

    [SerializeField]
    public bool ShareScale { get; set; }

    /// <summary>Seconds the others see it later, so that it moves smoothly although the network does not.</summary>
    [SerializeField]
    public float Smoothing { get; set; } = 0.1f;

    /// <summary>The object's scripts run on its owner's computer only, so that the keys move one's own character and not everybody's. Off: they run everywhere and ask <see cref="IsMine"/>.</summary>
    [SerializeField]
    public bool ScriptsOnlyForOwner { get; set; } = true;

    /// <summary>When its owner leaves it stays and becomes the host's. What stands in the scene always does.</summary>
    [SerializeField]
    public bool StaysWhenOwnerLeaves { get; set; }

    /// <summary>Whether others may <see cref="Take"/> or <see cref="Remove"/> it. Off for somebody's character.</summary>
    [SerializeField]
    public bool CanBeTaken { get; set; } = true;

    /// <summary>Whether this computer moves it. True for everything without a room.</summary>
    public bool IsMine => !Room.IsIn || (Thing is { } thing ? Room.Mine(thing) : What.Length == 0 || Made);

    /// <summary>Whose it is.</summary>
    public RoomPlayer Owner => Room.IsIn && Thing is { } thing ? Room.Players.FirstOrDefault(p => p.Number == thing.Owner) ?? Room.Host : Room.Me;

    /// <summary>It has another owner now.</summary>
    public event Action? OwnerIsAnother;

    internal string What { get; set; } = "";

    internal RoomThing? Thing { get; private set; }

    internal RoomObjectTraits Traits => (StaysWhenOwnerLeaves ? RoomObjectTraits.Stays : 0) | (CanBeTaken ? 0 : RoomObjectTraits.Locked) | (Made ? 0 : RoomObjectTraits.InScene);

    private bool Made => What.StartsWith("prefab:", StringComparison.Ordinal);

    private static float Now => (float)Stopwatch.GetElapsedTime(Began).TotalSeconds;

    /// <summary>Asks for the object: to push a crate, to drive a car. It is yours when <see cref="IsMine"/> says so, a moment later.</summary>
    public void Take()
    {
        if (Thing is { } thing && !IsMine)
        {
            Room.Send(Message.Create(RoomProtocol.Owner).WriteVarUInt(thing.Number));
        }
    }

    /// <summary>
    /// Takes the object away for everybody. When two do it at the same time only one gets true, so a coin counts once:
    /// <code>if (await coin.Remove()) { _coins++; }</code>
    /// </summary>
    public Task<bool> Remove() => Room.Remove(this);

    public override void Start()
    {
        if (Room.IsIn && What.Length == 0 && !GameObject.Scene.HadAtStart(GameObject))
        {
            Log.Warn($"{GameObject.Name} was made with Instantiate, so only this computer has it. Room.Spawn makes it for everybody.");
        }
    }

    public override void Update()
    {
        if (_follows && _way.Sample(Now - Math.Max(0f, Smoothing), out var state))
        {
            Apply(state);
        }
    }

    public override void OnDestroy()
    {
        Room.WentAway(this, GameObject.Scene.IsUnloading);
        Thing = null;
    }

    /// <summary>The room knows the object: as somebody else's, or as ours. Null: there is no room anymore.</summary>
    internal void Follow(RoomThing? thing)
    {
        Thing = thing;
        _way.Clear();
        (_sent, _anySeen) = ([], false);
        if (thing is not null)
        {
            thing.Instance = this;
            foreach (var member in Members)
            {
                member.Forget();
            }

            if (!Room.Mine(thing))
            {
                if (TryRead(thing.State, out _, out var state))
                {
                    Apply(state);
                    _way.Push(Now, state);
                }

                foreach (var (key, json) in thing.Values)
                {
                    ReceiveValue(key, json);
                }
            }
        }

        LetOwnerMoveIt();
    }

    internal void OwnerChanged()
    {
        _way.Clear();
        (_sent, _anySeen) = ([], false);
        LetOwnerMoveIt();
        OwnerIsAnother?.Invoke();
    }

    internal void ReceiveState(byte[] bytes)
    {
        // unreliable ones may overtake each other: an older one is no news
        if (!_follows || !TryRead(bytes, out var number, out var state) || (_anySeen && (sbyte)(number - _seen) <= 0))
        {
            return;
        }

        (_seen, _anySeen) = (number, true);
        _way.Push(Now, state);
    }

    internal void ReceiveValue(string key, string json) => Members.Find(m => m.Key == key)?.Receive(json);

    /// <summary>Tells the others what changed, not more than so many times a second.</summary>
    internal void SendChanges()
    {
        var now = Stopwatch.GetTimestamp();
        if (Thing is not { } thing || now - _sentAt < SendEvery)
        {
            return;
        }

        _sentAt = now;
        var state = StateNow();
        var same = state.AsSpan(1).SequenceEqual(_sent.Length > 0 ? _sent.AsSpan(1) : []);
        // The last one may get lost and none comes after it: say it a few times more.
        _reminders = same ? _reminders - 1 : Reminders;
        if (_reminders >= 0)
        {
            state[0] = ++_number;
            _sent = state;
            thing.State = state;
            Room.Send(Message.Create(RoomProtocol.State).WriteVarUInt(thing.Number).Write((ReadOnlySpan<byte>)state), DeliveryMethod.Unreliable);
        }

        foreach (var member in Members)
        {
            if (member.Changed() is { } json)
            {
                thing.Values[member.Key] = json;
                Room.Send(Message.Create(RoomProtocol.ObjectValue).WriteVarUInt(thing.Number).Write(member.Key).Write(json));
            }
        }
    }

    /// <summary>A number that goes up, what is in it, and that: place, turn, size.</summary>
    internal byte[] StateNow()
    {
        var bytes = new byte[2 + (SharePosition ? 12 : 0) + (ShareRotation ? 4 : 0) + (ShareScale ? 12 : 0)];
        bytes[0] = _number;
        bytes[1] = (byte)((SharePosition ? TransformState.PositionBit : 0) | (ShareRotation ? TransformState.RotationBit : 0) | (ShareScale ? TransformState.ScaleBit : 0));
        var at = 2;
        void Write(Vector3 value)
        {
            foreach (var number in (ReadOnlySpan<float>)[value.X, value.Y, value.Z])
            {
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(at), number);
                at += 4;
            }
        }

        if (SharePosition)
        {
            Write(Transform.Position);
        }

        if (ShareRotation)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), QuaternionCodec.Compress(Transform.Rotation));
            at += 4;
        }

        if (ShareScale)
        {
            Write(Transform.LocalScale);
        }

        return bytes;
    }

    internal static Vector3 PlaceIn(byte[] bytes) => TryRead(bytes, out _, out var state) && (state.Flags & TransformState.PositionBit) != 0 ? state.Position : Vector3.Zero;

    /// <summary>The bytes are another player's: what is too short or no number at all is not taken.</summary>
    private static bool TryRead(byte[] bytes, out byte number, out TransformState state)
    {
        (number, state) = (0, new TransformState(0, Vector3.Zero, Quaternion.Identity, Vector3.One));
        if (bytes.Length < 2)
        {
            return false;
        }

        (number, var flags, var at) = (bytes[0], bytes[1], 2);
        if (bytes.Length < 2 + ((flags & TransformState.PositionBit) != 0 ? 12 : 0) + ((flags & TransformState.RotationBit) != 0 ? 4 : 0) + ((flags & TransformState.ScaleBit) != 0 ? 12 : 0))
        {
            return false;
        }

        Vector3 Read()
        {
            var value = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(at)), BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(at + 4)), BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(at + 8)));
            at += 12;
            return value;
        }

        var (position, rotation, scale) = (Vector3.Zero, Quaternion.Identity, Vector3.One);
        if ((flags & TransformState.PositionBit) != 0)
        {
            position = Read();
        }

        if ((flags & TransformState.RotationBit) != 0)
        {
            rotation = QuaternionCodec.Decompress(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)));
            at += 4;
        }

        if ((flags & TransformState.ScaleBit) != 0)
        {
            scale = Read();
        }

        state = new TransformState(flags, position, rotation, scale);
        return float.IsFinite(position.X + position.Y + position.Z + scale.X + scale.Y + scale.Z);
    }

    private void Apply(TransformState state)
    {
        if ((state.Flags & TransformState.PositionBit) != 0)
        {
            Transform.Position = state.Position;
        }

        if ((state.Flags & TransformState.RotationBit) != 0)
        {
            Transform.Rotation = state.Rotation;
        }

        if ((state.Flags & TransformState.ScaleBit) != 0)
        {
            Transform.LocalScale = state.Scale;
        }
    }

    private List<SharedMember> Members => _members ??= SharedMember.Of(GameObject);

    /// <summary>On other computers than its owner's neither physics nor its scripts move it.</summary>
    private void LetOwnerMoveIt()
    {
        _follows = Thing is { } thing && !Room.Mine(thing);
        foreach (var mover in GameObject.Components.OfType<IGivesWay>())
        {
            mover.GivesWay = _follows;
        }

        if (_follows && ScriptsOnlyForOwner && _held.Count == 0)
        {
            foreach (var script in GameObject.Scripts.Where(c => c.Enabled).ToArray())
            {
                script.Enabled = false;
                _held.Add(script);
            }
        }
        else if (!_follows)
        {
            foreach (var script in _held.Where(c => !c.IsDestroyed))
            {
                script.Enabled = true;
            }

            _held.Clear();
        }
    }

    /// <summary>One marked field or property of a script on the object.</summary>
    private sealed class SharedMember(Component owner, MemberInfo member, SharedAttribute shared)
    {
        private object? _last;
        private string? _json;

        public string Key { get; } = $"{owner.GetType().Name}.{member.Name}";

        private Type Type => member is FieldInfo of ? of.FieldType : ((PropertyInfo)member).PropertyType;

        public static List<SharedMember> Of(GameObject thing) =>
        [
            .. from component in thing.Components
               from member in component.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
               let shared = member.GetCustomAttribute<SharedAttribute>()
               where shared is not null && member is FieldInfo or PropertyInfo { CanRead: true, CanWrite: true }
               select new SharedMember(component, member, shared),
        ];

        public void Forget() => (_last, _json) = (null, null);

        /// <summary>The value as JSON when it is another than the one told last.</summary>
        public string? Changed()
        {
            var value = Value;
            if (_json is not null && (Type.IsPrimitive || Type.IsEnum || Type == typeof(string)) && Equals(value, _last))
            {
                return null; // most are, most of the time: nothing to write
            }

            var json = value is null ? "" : Room.ToJson(value);
            (_last, var before, _json) = (value, _json, json);
            return json == before || json.Length > RoomProtocol.MaxValue ? null : json;
        }

        public void Receive(string json)
        {
            if (owner.IsDestroyed || json == _json)
            {
                return;
            }

            var value = json.Length == 0 ? null : Room.ReadAs(json, Type);
            if (value is null && (json.Length > 0 || Type.IsValueType))
            {
                return;
            }

            (Value, _last, _json) = (value, value, json);
            if (shared.Changed.Length > 0)
            {
                var method = owner.GetType().GetMethod(shared.Changed, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [])
                    ?? throw new MissingMethodException(owner.GetType().Name, shared.Changed);
                method.Invoke(owner, null);
            }
        }

        private object? Value
        {
            get => member is FieldInfo of ? of.GetValue(owner) : ((PropertyInfo)member).GetValue(owner);
            set
            {
                if (member is FieldInfo of)
                {
                    of.SetValue(owner, value);
                }
                else
                {
                    ((PropertyInfo)member).SetValue(owner, value);
                }
            }
        }
    }
}
