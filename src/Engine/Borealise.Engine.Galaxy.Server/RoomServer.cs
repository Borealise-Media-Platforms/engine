// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Galaxy.Server;

/// <summary>How much a <see cref="RoomServer"/> gives away.</summary>
public sealed record RoomLimits(int Rooms = 200, int PlayersPerRoom = 16, int ValuesPerRoom = 512, int ObjectsPerRoom = 512, int ValuesPerObject = 32);

/// <summary>
/// A server for any game that uses <c>Room</c>: players with the same game and room name are together. It passes on what they send, keeps
/// the values and objects of a room for those who come later, and knows nothing of the game. A room is there as long as somebody is in it.
/// The player who is there longest is the host: what stands in the scene is theirs, and passes to the next when they leave.
/// </summary>
public sealed partial class RoomServer(GameServerOptions options, RoomLimits? limits = null, ILoggerFactory? logger = null) : GameServer(options, logger)
{
    private const int PerTick = 40;
    private readonly RoomLimits _limits = limits ?? new RoomLimits();
    private readonly Dictionary<(string Game, string Name), Room> _rooms = [];
    private readonly Dictionary<uint, (Room Room, uint Number)> _where = [];
    private readonly Dictionary<uint, Queue<Message>> _catchingUp = [];

    public int Rooms => _rooms.Count;

    public int Players => _where.Count;

    protected override void OnClientDisconnected(uint clientId, DisconnectReason reason)
    {
        _catchingUp.Remove(clientId);
        if (!_where.Remove(clientId, out var place))
        {
            return;
        }

        var (room, player) = place;
        room.Players.RemoveAll(p => p.Id == player);
        if (room.Players.Count == 0)
        {
            _rooms.Remove(room.Key);
            LogClosed(Logger, room.Key.Name);
            return;
        }

        var left = Message.Create(RoomProtocol.Left);
        left.WriteVarUInt(player).WriteVarUInt(room.Host);
        ToRoom(room, left);
        foreach (var (id, thing) in room.Objects.Where(o => o.Value.Owner == player).ToList())
        {
            if ((thing.Flags & (RoomObjectTraits.Stays | RoomObjectTraits.InScene)) != 0)
            {
                Give(room, id, thing, room.Host);
            }
            else
            {
                Remove(room, id, thing, player);
            }
        }
    }

    protected override void OnMessage(uint clientId, Message message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Id == RoomProtocol.Join)
        {
            OnJoin(clientId, message);
        }
        else if (_where.TryGetValue(clientId, out var place))
        {
            var (room, player) = place;
            switch (message.Id)
            {
                case RoomProtocol.Value:
                    OnValue(room, player, message);
                    break;
                case RoomProtocol.Tell:
                    OnTell(room, player, message);
                    break;
                case RoomProtocol.Spawn:
                    OnSpawn(room, player, message);
                    break;
                case RoomProtocol.State:
                    OnState(room, player, message);
                    break;
                case RoomProtocol.ObjectValue:
                    OnObjectValue(room, player, message);
                    break;
                case RoomProtocol.Remove when Thing(room, message) is ({ } id, { } thing) && MayTake(thing, player):
                    Remove(room, id, thing, player);
                    break;
                case RoomProtocol.Owner when Thing(room, message) is ({ } id, { } thing) && MayTake(thing, player):
                    Give(room, id, thing, player);
                    break;
            }
        }
    }

    /// <summary>
    /// Somebody new hears of everything that is there a little at a time: a connection takes only so many reliable messages at once.
    /// What happens meanwhile waits behind it, so that nothing old comes after something new.
    /// </summary>
    protected override void OnTick(float deltaSeconds)
    {
        foreach (var (player, waiting) in _catchingUp)
        {
            for (var i = 0; i < PerTick && waiting.TryDequeue(out var message); i++)
            {
                Send(player, message);
            }

            if (waiting.Count == 0)
            {
                _catchingUp.Remove(player);
            }
        }
    }

    private void Post(uint player, Message message)
    {
        if (_catchingUp.TryGetValue(player, out var waiting))
        {
            waiting.Enqueue(message);
        }
        else
        {
            Send(player, message);
        }
    }

    private static bool MayTake(Shared thing, uint player) => thing.Owner == player || (thing.Flags & RoomObjectTraits.Locked) == 0;

    private void OnJoin(uint clientId, Message message)
    {
        var (version, game, name) = (message.ReadByte(), message.ReadString(), RoomProtocol.RoomName(message.ReadString()));
        var player = message.ReadString().Trim();
        if (_where.ContainsKey(clientId))
        {
            return;
        }

        var refusal = version != RoomProtocol.Version ? RoomRefusal.OtherVersion
            : message.Failed || name.Length == 0 || game.Length is 0 or > RoomProtocol.MaxKey ? RoomRefusal.BadRequest
            : _rooms.TryGetValue((game, name), out var room) ? room.Players.Count >= _limits.PlayersPerRoom ? RoomRefusal.RoomFull : RoomRefusal.None
            : _rooms.Count >= _limits.Rooms ? RoomRefusal.NoMoreRooms : RoomRefusal.None;
        if (refusal != RoomRefusal.None)
        {
            Post(clientId, Message.Create(RoomProtocol.Refused).Write((byte)refusal));
            return;
        }

        if (!_rooms.TryGetValue((game, name), out room))
        {
            _rooms[(game, name)] = room = new Room((game, name));
            LogOpened(Logger, name);
        }

        player = player.Length > RoomProtocol.MaxName ? player[..RoomProtocol.MaxName] : player;
        var joined = Message.Create(RoomProtocol.Joined);
        joined.WriteVarUInt(++room.LastPlayer).Write(player);
        ToRoom(room, joined);
        room.Players.Add((room.LastPlayer, player, clientId));
        _where[clientId] = (room, room.LastPlayer);

        _catchingUp[clientId] = new Queue<Message>();
        var welcome = Message.Create(RoomProtocol.Welcome);
        welcome.WriteVarUInt(room.LastPlayer).WriteVarUInt(room.Host).Write(name).WriteVarUInt((uint)room.Players.Count);
        foreach (var (id, called, _) in room.Players)
        {
            welcome.WriteVarUInt(id).Write(called);
        }

        Post(clientId, welcome);
        foreach (var (key, (from, json)) in room.Values)
        {
            Post(clientId, Message.Create(RoomProtocol.Value).WriteVarUInt(from).Write(key).Write(json));
        }

        foreach (var (id, thing) in room.Objects)
        {
            Post(clientId, thing.Told(id, 0));
            foreach (var (key, json) in thing.Values)
            {
                Post(clientId, Message.Create(RoomProtocol.ObjectValue).WriteVarUInt(id).Write(key).Write(json));
            }
        }

        foreach (var what in room.Gone)
        {
            Post(clientId, new Shared(0, what, RoomObjectTraits.InScene, []).Told(0, 0)); // number 0: it is not there anymore
        }

        Post(clientId, Message.Create(RoomProtocol.Ready));
    }

    private void OnValue(Room room, uint from, Message message)
    {
        var (key, json) = (message.ReadString(), message.ReadString());
        if (message.Failed || key.Length is 0 or > RoomProtocol.MaxKey || json.Length > RoomProtocol.MaxValue || (!room.Values.ContainsKey(key) && room.Values.Count >= _limits.ValuesPerRoom))
        {
            return;
        }

        if (json.Length == 0)
        {
            room.Values.Remove(key);
        }
        else
        {
            room.Values[key] = (from, json);
        }

        ToRoom(room, Message.Create(RoomProtocol.Value).WriteVarUInt(from).Write(key).Write(json)); // to the sender too: everybody has the same last one
    }

    private void OnTell(Room room, uint from, Message message)
    {
        var (to, name, json) = (message.ReadVarUInt(), message.ReadString(), message.ReadString());
        if (message.Failed || name.Length is 0 or > RoomProtocol.MaxKey || json.Length > RoomProtocol.MaxValue)
        {
            return;
        }

        foreach (var (_, _, client) in room.Players.Where(p => to == 0 ? p.Id != from : p.Id == to))
        {
            Post(client, Message.Create(RoomProtocol.Tell).WriteVarUInt(from).Write(name).Write(json));
        }
    }

    private void OnSpawn(Room room, uint from, Message message)
    {
        var (token, what, flags, state) = (message.ReadVarUInt(), message.ReadString(), (RoomObjectTraits)message.ReadByte(), message.ReadBytes());
        if (message.Failed || what.Length is 0 or > RoomProtocol.MaxWhat || state.Length > RoomProtocol.MaxState || room.Objects.Count >= _limits.ObjectsPerRoom)
        {
            return;
        }

        if ((flags & RoomObjectTraits.InScene) != 0 && (room.Gone.Contains(what) || room.Objects.Values.Any(o => o.What == what)))
        {
            return; // everybody has it from the scene, and somebody told of it before
        }

        var (id, thing) = (++room.LastObject, new Shared(from, what, flags, state));
        room.Objects[id] = thing;
        foreach (var (player, _, client) in room.Players)
        {
            Post(client, thing.Told(id, player == from ? token : 0));
        }
    }

    private void OnState(Room room, uint from, Message message)
    {
        var (id, state) = (message.ReadVarUInt(), message.ReadBytes());
        if (message.Failed || state.Length > RoomProtocol.MaxState || !room.Objects.TryGetValue(id, out var thing) || thing.Owner != from)
        {
            return;
        }

        thing.State = state;
        foreach (var (_, _, client) in room.Players.Where(p => p.Id != from))
        {
            Send(client, Message.Create(RoomProtocol.State).WriteVarUInt(id).Write((ReadOnlySpan<byte>)state), DeliveryMethod.Unreliable);
        }
    }

    private void OnObjectValue(Room room, uint from, Message message)
    {
        var (id, key, json) = (message.ReadVarUInt(), message.ReadString(), message.ReadString());
        if (message.Failed || key.Length is 0 or > RoomProtocol.MaxKey || json.Length > RoomProtocol.MaxValue || !room.Objects.TryGetValue(id, out var thing) || thing.Owner != from
            || (!thing.Values.ContainsKey(key) && thing.Values.Count >= _limits.ValuesPerObject))
        {
            return;
        }

        thing.Values[key] = json;
        foreach (var (_, _, client) in room.Players.Where(p => p.Id != from))
        {
            Post(client, Message.Create(RoomProtocol.ObjectValue).WriteVarUInt(id).Write(key).Write(json));
        }
    }

    private static (uint? Id, Shared? Thing) Thing(Room room, Message message)
    {
        var id = message.ReadVarUInt();
        return !message.Failed && room.Objects.TryGetValue(id, out var thing) ? (id, thing) : (null, null);
    }

    private void Give(Room room, uint id, Shared thing, uint to)
    {
        thing.Owner = to;
        ToRoom(room, Message.Create(RoomProtocol.Owner).WriteVarUInt(id).WriteVarUInt(to));
    }

    private void Remove(Room room, uint id, Shared thing, uint by)
    {
        room.Objects.Remove(id);
        if ((thing.Flags & RoomObjectTraits.InScene) != 0 && room.Gone.Count < _limits.ObjectsPerRoom)
        {
            room.Gone.Add(thing.What);
        }

        ToRoom(room, Message.Create(RoomProtocol.Remove).WriteVarUInt(id).WriteVarUInt(by));
    }

    private void ToRoom(Room room, Message message)
    {
        foreach (var (_, _, client) in room.Players)
        {
            Post(client, message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {Room} is open")]
    private static partial void LogOpened(ILogger logger, string room);

    [LoggerMessage(Level = LogLevel.Information, Message = "Room {Room} is empty and closed")]
    private static partial void LogClosed(ILogger logger, string room);

    private sealed class Room((string Game, string Name) key)
    {
        public (string Game, string Name) Key { get; } = key;

        public List<(uint Id, string Name, uint Client)> Players { get; } = []; // in the order they came

        public uint Host => Players[0].Id;

        public Dictionary<string, (uint From, string Json)> Values { get; } = new(StringComparer.Ordinal);

        public Dictionary<uint, Shared> Objects { get; } = [];

        /// <summary>What stood in the scene and was taken away.</summary>
        public HashSet<string> Gone { get; } = new(StringComparer.Ordinal);

        public uint LastObject { get; set; }

        /// <summary>The number of who came last: 1 for the first, and never given twice.</summary>
        public uint LastPlayer { get; set; }
    }

    private sealed class Shared(uint owner, string what, RoomObjectTraits flags, byte[] state)
    {
        public uint Owner { get; set; } = owner;

        public string What { get; } = what;

        public RoomObjectTraits Flags { get; } = flags;

        public byte[] State { get; set; } = state;

        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public Message Told(uint id, uint token) => Message.Create(RoomProtocol.Spawn).WriteVarUInt(id).WriteVarUInt(Owner).WriteVarUInt(token).Write(What).Write((byte)Flags).Write((ReadOnlySpan<byte>)State);
    }
}
