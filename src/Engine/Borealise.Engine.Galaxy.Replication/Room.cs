// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Galaxy;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine;

/// <summary>Somebody in the <see cref="Room"/>.</summary>
public sealed class RoomPlayer
{
    internal RoomPlayer(uint number, string name) => (Number, Name) = (number, name);

    /// <summary>Theirs as long as they are here. Somebody who comes back has another.</summary>
    public uint Number { get; }

    public string Name { get; }

    public bool IsMe => this == Room.Me;

    /// <summary>Whether what stands in the scene belongs to them: the one who is here longest.</summary>
    public bool IsHost => this == Room.Host;

    public override string ToString() => Name.Length > 0 ? Name : $"Player {Number}";
}

/// <summary>
/// Playing together. Everybody who joins the same room of the same game sees the same shared objects (<see cref="SharedObject"/>) and the
/// same values. No code runs on a server: each player's computer moves what belongs to it, the rest comes from the others.
/// <code>
/// await Room.Join("FRIENDS");                       // or RoomPlayers in the scene, without code
/// Room.Set("score", 3);                             // the same for everybody, also for those who come later
/// var score = Room.Get("score", 0);
/// Room.On&lt;string&gt;(this, "chat", (who, text) => ...);  // said once
/// Room.Tell("chat", "Hello");
/// </code>
/// Without a room all of it works for one player alone, so that a game needs to be written only once.
/// </summary>
public static partial class Room
{
    public const int DefaultPort = 7777;
    private const string LinkWord = "room=";
    private static readonly GameLog Log = GameLog.For(typeof(Room));
    private static readonly List<RoomPlayer> People = [];
    private static readonly Dictionary<string, RoomValue> Values = new(StringComparer.Ordinal);
    private static readonly List<Listener> Listeners = [];
    private static readonly RoomPlayer Alone = new(1, "");
    private static GalaxyClient? _client;
    private static TaskCompletionSource<bool>? _joining;
    private static uint _me, _host;
    private static bool _ticking;
    private static string _playerName = "", _wanted = "";

    /// <summary>
    /// Where rooms are: <c>example.com</c>, <c>example.com:7777</c> or <c>https://example.com/game/</c>. Empty: the page the game runs
    /// in, or this computer. <c>brls host</c> runs such a server.
    /// </summary>
    public static string Server { get; set; } = "";

    /// <summary>The name of the room; empty outside of one.</summary>
    public static string Name { get; private set; } = "";

    public static bool IsIn { get; private set; }

    /// <summary>Everybody in the room, the host first. Alone it is only you.</summary>
    public static IReadOnlyList<RoomPlayer> Players => IsIn ? People : [Alone];

    public static RoomPlayer Me => IsIn ? People.Find(p => p.Number == _me) ?? Alone : Alone;

    public static RoomPlayer Host => IsIn ? People.Find(p => p.Number == _host) ?? Me : Alone;

    /// <summary>Whether this computer decides what belongs to nobody else: enemies, the clock, who has won. True without a room.</summary>
    public static bool IsHost => !IsIn || _me == _host;

    /// <summary>Milliseconds to the server and back, or null.</summary>
    public static double? RoundTripMs => _client?.RoundTripMs;

    /// <summary>Why the last <see cref="Join"/> did not work or the room was lost, in words for the player; else empty.</summary>
    public static string Problem { get; private set; } = "";

    /// <summary>The address that brings a friend into this room: the game's page with the room in it. Empty when the server's address is no page.</summary>
    public static string Link => IsIn && PageOf(Server) is { } page ? $"{page.GetLeftPart(UriPartial.Path)}?{LinkWord}{Name}" : "";

    public static event Action<RoomPlayer>? PlayerJoined;

    public static event Action<RoomPlayer>? PlayerLeft;

    /// <summary>A value of the room has changed: its key.</summary>
    public static event Action<string>? Changed;

    /// <summary>The connection is gone, and with it everybody else. <see cref="Problem"/> says why. Not after <see cref="Leave"/>.</summary>
    public static event Action? Lost;

    /// <summary>
    /// Joins a room, or opens it when nobody is there. Without a name it is the one in the page's address (<see cref="Link"/>), and without
    /// that a new one. A whole link works too.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="Problem"/> says why, and the game goes on for one.</returns>
    public static Task<bool> Join(string room = "", string player = "")
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(player);
        Leave();
        if (Uri.TryCreate(room.Trim(), UriKind.Absolute, out var link) && link.Scheme is "http" or "https")
        {
            Server = link.GetLeftPart(UriPartial.Path);
            room = RoomIn(link);
        }

        _wanted = RoomProtocol.RoomName(room.Length > 0 ? room : Application.Page is { } page ? RoomIn(page) : "");
        _wanted = _wanted.Length > 0 ? _wanted : RoomProtocol.NewRoomName();
        (_playerName, Problem) = (player.Trim(), "");
        RoomRunner.Begin();
        var client = _client = new GalaxyClient();
        client.Connected += () => client.Send(Message.Create(RoomProtocol.Join).Write(RoomProtocol.Version).Write(Application.GameName).Write(_wanted).Write(_playerName));
        client.Disconnected += reason =>
        {
            if (client == _client)
            {
                End(WordsFor(reason));
            }
        };
        client.MessageReceived += message =>
        {
            if (client == _client) // not what comes after leaving
            {
                OnMessage(message);
            }
        };
        _joining = new TaskCompletionSource<bool>();
        var joined = _joining.Task;
        try
        {
            if (!Connect(client, Server.Trim()))
            {
                End($"There is no server at '{Server}'.");
            }
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException or System.Net.Sockets.SocketException)
        {
            End($"'{Server}' is not the address of a server.");
        }

        return joined;
    }

    /// <summary>Leaves the room. Objects of others go, one's own stay.</summary>
    public static void Leave() => End("");

    /// <summary>A value of the room, or the fallback when nobody has set it or it is something else.</summary>
    public static T Get<T>(string key, T fallback)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return Values.TryGetValue(key, out var value) ? value.As(fallback) : fallback;
    }

    /// <summary>Sets a value for everybody in the room, and for those who come later. Whoever is last wins, so let one computer count: <c>if (Room.IsHost)</c>.</summary>
    public static void Set<T>(string key, T value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var json = value is null ? "" : ToJson(value);
        if (key.Length > RoomProtocol.MaxKey || json.Length > RoomProtocol.MaxValue)
        {
            throw new ArgumentException($"The value '{key}' is too large for a room: at most {RoomProtocol.MaxKey} letters for the key and {RoomProtocol.MaxValue} for the value.", nameof(value));
        }

        var known = Values.GetValueOrDefault(key);
        if ((known?.Json ?? "") == json)
        {
            return;
        }

        var mine = IsIn ? (known?.Mine ?? 0) + 1 : 0;
        Values[key] = new RoomValue(json) { Mine = mine };
        if (IsIn)
        {
            _client?.Send(Message.Create(RoomProtocol.Value).Write(key).Write(json));
        }

        Changed?.Invoke(key);
    }

    /// <summary>Says something once, to everybody else or to one. Who comes later does not hear it.</summary>
    public static void Tell<T>(string name, T value, RoomPlayer? to = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (IsIn && to != Me)
        {
            _client?.Send(Message.Create(RoomProtocol.Tell).WriteVarUInt(to?.Number ?? 0).Write(name).Write(value is null ? "" : ToJson(value)));
        }
    }

    /// <summary>Hears what others <see cref="Tell{T}"/>, for as long as the component is there.</summary>
    public static void On<T>(Component listener, string name, Action<RoomPlayer, T> heard)
    {
        ArgumentNullException.ThrowIfNull(listener);
        ArgumentNullException.ThrowIfNull(heard);
        Listeners.RemoveAll(l => l.Owner.IsDestroyed);
        Listeners.Add(new Listener(listener, name, (from, json) =>
        {
            if (Read<T>(json, out var value))
            {
                heard(from, value!);
            }
        }));
    }

    internal static string ToJson(object value) => JToken.FromObject(value, BrlsJson.CreateSerializer()).ToString(Formatting.None);

    /// <summary>What others send is read as any file from outside is: what does not fit is left out.</summary>
    internal static bool Read<T>(string json, out T? value)
    {
        value = default;
        if (json.Length == 0)
        {
            return default(T) is null;
        }

        if (ReadAs(json, typeof(T)) is T read)
        {
            value = read;
            return true;
        }

        return false;
    }

    internal static object? ReadAs(string json, Type type)
    {
        try
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 };
            return BrlsJson.CreateSerializer().Deserialize(reader, type);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            Log.Debug($"Something another player sent is no {type.Name}: {ex.Message}");
            return null;
        }
    }

    internal static void Send(Message message, DeliveryMethod method = DeliveryMethod.Reliable) => _client?.Send(message, method);

    /// <summary>The network's turn, once a frame.</summary>
    internal static void Tick()
    {
        if (_client is { } client)
        {
            _ticking = true;
            client.Tick();
            _ticking = false;
            if (client != _client)
            {
                client.Dispose(); // left or lost meanwhile: not while it was at work
            }
        }

        if (IsIn)
        {
            TickObjects();
        }
    }

    /// <summary>The game is over, or Play Mode in the editor: nothing of it may be left, scripts are unloaded.</summary>
    internal static void Forget()
    {
        Leave();
        (Server, Problem) = ("", "");
        Values.Clear();
        Listeners.Clear();
        (PlayerJoined, PlayerLeft, Changed, Lost) = (null, null, null, null);
    }

    /// <summary>The room in an address: <c>...?room=NAME</c>.</summary>
    internal static string RoomIn(Uri address) =>
        address.Query.TrimStart('?').Split('&').FirstOrDefault(q => q.StartsWith(LinkWord, StringComparison.OrdinalIgnoreCase)) is { } found ? Uri.UnescapeDataString(found[LinkWord.Length..]) : "";

    /// <summary>The address to open a WebSocket at, for a page or in a browser; null where UDP to host and port will do.</summary>
    internal static Uri? SocketOf(string server, bool browser)
    {
        if (PageOf(server) is { } page)
        {
            return new UriBuilder(new Uri(page, "room")) { Scheme = page.Scheme == "https" ? "wss" : "ws", Port = page.Port, Query = "" }.Uri;
        }

        return browser ? new Uri($"ws://{(server.Contains(':', StringComparison.Ordinal) ? server : $"{server}:{DefaultPort}")}/room") : null;
    }

    private static Uri? PageOf(string server) => server.Length == 0 ? Application.Page is { Scheme: "http" or "https" } here ? here : null
        : Uri.TryCreate(server, UriKind.Absolute, out var page) && page.Scheme is "http" or "https" ? page : null;

    private static string WordsFor(DisconnectReason reason) => reason switch
    {
        DisconnectReason.Timeout => IsIn ? "The connection was lost." : "No server answers.",
        DisconnectReason.Rejected => "The server is full, or of another version.",
        _ => "The server closed the connection.",
    };

    private static bool Connect(GalaxyClient client, string server)
    {
        if (SocketOf(server, OperatingSystem.IsBrowser()) is { } socket)
        {
            return client.Connect(socket);
        }

        var colon = server.LastIndexOf(':');
        var (host, port) = colon > 0 && int.TryParse(server[(colon + 1)..], System.Globalization.CultureInfo.InvariantCulture, out var written) ? (server[..colon], written) : (server, DefaultPort);
        return client.Connect(host.Length > 0 ? host : "127.0.0.1", port);
    }

    private static void End(string problem)
    {
        var (client, joining, was) = (_client, _joining, IsIn);
        (_client, _joining, IsIn, Name) = (null, null, false, "");
        if (client is null)
        {
            return;
        }

        if (client.State == GalaxyClientState.Connected)
        {
            client.Disconnect();
        }

        if (!_ticking)
        {
            client.Dispose();
        }

        Problem = problem;
        People.Clear();
        ForgetObjects();
        if (problem.Length > 0)
        {
            Log.Info($"No room: {problem}");
        }

        joining?.TrySetResult(false);
        if (was && problem.Length > 0)
        {
            Lost?.Invoke();
        }
    }

    private static void OnMessage(Message message)
    {
        switch (message.Id)
        {
            case RoomProtocol.Welcome:
                (_me, _host, var name) = (message.ReadVarUInt(), message.ReadVarUInt(), message.ReadString());
                People.Clear();
                for (var left = message.ReadVarUInt(); left > 0 && !message.Failed; left--)
                {
                    People.Add(new RoomPlayer(message.ReadVarUInt(), message.ReadString()));
                }

                Values.Clear(); // the room's count, not those from before
                Name = name;
                break;
            case RoomProtocol.Ready:
                IsIn = true;
                Log.Info($"In room {Name} with {People.Count - 1} others");
                if (Server.Length == 0)
                {
                    Application.ShowInAddress(LinkWord + Name); // the address line is the link for friends
                }

                ShareScene();
                _joining?.TrySetResult(true);
                _joining = null;
                break;
            case RoomProtocol.Refused:
                End((RoomRefusal)message.ReadByte() switch
                {
                    RoomRefusal.RoomFull => "The room is full.",
                    RoomRefusal.NoMoreRooms => "The server has no more rooms.",
                    RoomRefusal.OtherVersion => "The game and the server are of different versions.",
                    _ => "The server did not understand the game.",
                });
                break;
            case RoomProtocol.Joined:
                var joined = new RoomPlayer(message.ReadVarUInt(), message.ReadString());
                People.Add(joined);
                PlayerJoined?.Invoke(joined);
                break;
            case RoomProtocol.Left:
                var (number, host) = (message.ReadVarUInt(), message.ReadVarUInt());
                var gone = People.Find(p => p.Number == number);
                People.RemoveAll(p => p.Number == number);
                _host = host;
                if (gone is not null)
                {
                    PlayerLeft?.Invoke(gone);
                }

                break;
            case RoomProtocol.Value:
                OnValue(message.ReadVarUInt(), message.ReadString(), message.ReadString());
                break;
            case RoomProtocol.Tell:
                var (from, about, json) = (message.ReadVarUInt(), message.ReadString(), message.ReadString());
                if (People.Find(p => p.Number == from) is { } who)
                {
                    foreach (var listener in Listeners.Where(l => l.Name == about && !l.Owner.IsDestroyed).ToArray())
                    {
                        listener.Heard(who, json);
                    }
                }

                break;
            default:
                OnObjectMessage(message);
                break;
        }
    }

    private static void OnValue(uint from, string key, string json)
    {
        var known = Values.GetValueOrDefault(key);
        if (known is { Mine: > 0 })
        {
            // Ours is on its way and comes after this one: the server's order is everybody's.
            known.Mine -= from == _me ? 1 : 0;
            return;
        }

        if ((known?.Json ?? "") == json)
        {
            return;
        }

        Values[key] = new RoomValue(json);
        Changed?.Invoke(key);
    }

    private sealed record Listener(Component Owner, string Name, Action<RoomPlayer, string> Heard);

    private sealed class RoomValue(string json)
    {
        private object? _read;
        private Type? _type;

        public string Json { get; } = json;

        /// <summary>How many of our own changes are on their way to the server and back.</summary>
        public int Mine { get; set; }

        public T As<T>(T fallback)
        {
            if (_type != typeof(T))
            {
                (_read, _type) = (Json.Length == 0 ? null : ReadAs(Json, typeof(T)), typeof(T)); // asked for every frame, read once
            }

            return _read is T value ? value : fallback;
        }
    }
}

/// <summary>Gives the room its turn every frame, and goes along from scene to scene.</summary>
internal sealed class RoomRunner : Component
{
    private static RoomRunner? _runner;
    private Scene? _seen;

    public static void Begin()
    {
        if (_runner is { IsDestroyed: false } there && there.GameObject.Scene == SceneManager.ActiveScene)
        {
            return;
        }

        _runner = SceneManager.ActiveScene.CreateGameObject("Room").AddComponent<RoomRunner>();
        DontDestroyOnLoad(_runner.GameObject);
    }

    public override void Update()
    {
        Room.Tick();
        if (_seen != GameObject.Scene)
        {
            _seen = GameObject.Scene;
            Room.ShareScene();
        }
    }

    public override void OnDestroy()
    {
        if (_runner == this)
        {
            _runner = null;
            Room.Forget();
        }
    }
}
