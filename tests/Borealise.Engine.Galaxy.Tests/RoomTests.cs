// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Net;
using System.Net.Http;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Galaxy.Server;
using Borealise.Engine.Galaxy.Transport;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Galaxy.Tests;

/// <summary>Playing together over a real server on this computer: the game in a scene, the others as bare clients that speak the same protocol.</summary>
[Collection("Room")] // the room of a game is one for the process
public sealed class RoomTests : IDisposable
{
    private const string Coin = "7d1c6a7e-9b53-4d1e-8a0c-3f0d5a6b1c11";
    private readonly RoomServer _server = new(new GameServerOptions { Port = 0, MaxClientsPerAddress = 64 }, new RoomLimits { PlayersPerRoom = 3 });
    private readonly int _port;
    private readonly Scene _scene = new("Room");
    private readonly List<Other> _others = [];
    private double _time;
    private long _frame;

    public RoomTests()
    {
        _port = _server.Start().Port;
        _scene.Prefabs = new Prefabs();
        _scene.RethrowScriptExceptions = true;
    }

    public void Dispose()
    {
        _scene.Unload();
        _others.ForEach(o => o.Client.Dispose());
        _server.Dispose();
    }

    [Fact]
    public void Values_AreTheSameForEverybody_AndForWhoComesLater()
    {
        var game = Begin();
        Assert.True(Room.IsHost);
        In(() => Room.Set("score", 1)); // alone, and forgotten with the room
        Join("friends!");
        Assert.Equal(("FRIENDS", 0, true), (Room.Name, Room.Get("score", 0), Room.IsHost));

        var heard = new List<string>();
        var (come, left) = (new List<string>(), new List<string>());
        In(() =>
        {
            Room.PlayerJoined += p => come.Add(p.Name);
            Room.PlayerLeft += p => left.Add(p.Name);
            Room.On<string>(game, "chat", (who, text) => heard.Add($"{who}: {text}"));
            Room.Set("score", 5);
            Room.Set("places", new List<Vector2> { new(1f, 2f) });
        });
        var ala = Meet("Ala", "friends");
        Until(() => ala.Ready && Room.Players.Count == 2);
        Assert.Equal("5", ala.Values["score"]);
        ala.Client.Send(Message.Create(RoomProtocol.Tell).WriteVarUInt(0).Write("chat").Write("\"hello\""));
        ala.Client.Send(Message.Create(RoomProtocol.Tell).WriteVarUInt(0).Write("chat").Write("{ not json"));
        ala.Client.Send(Message.Create(RoomProtocol.Value).Write("score").Write("8"));
        Until(() => Room.Get("score", 0) == 8 && heard.Count > 0);
        Assert.Equal(["Ala: hello"], heard);
        Assert.Equal(-1, Room.Get("places", -1)); // something else than asked for
        Assert.Equal(new Vector2(1f, 2f), Room.Get<List<Vector2>>("places", [])[0]);

        // both at once: whoever the server heard last, and the same for both
        In(() => Room.Set("score", 9));
        ala.Client.Send(Message.Create(RoomProtocol.Value).Write("score").Write("10"));
        Steps(20);
        Assert.Equal(ala.Values["score"], Room.Get("score", 0).ToString(System.Globalization.CultureInfo.InvariantCulture));

        In(() => Room.Tell("chat", 7, Room.Players[1]));
        Until(() => ala.Told.Count > 0);
        Assert.Equal("chat 7", ala.Told[0]);
        ala.Client.Disconnect();
        Until(() => Room.Players.Count == 1);
        Assert.Equal(["Ala"], come);
        Assert.Equal(["Ala"], left);
        In(Room.Leave);
        Steps(5);
        Assert.Equal((false, 0, ""), (Room.IsIn, _server.Players, Room.Problem));
    }

    [Fact]
    public void AnObject_StandsWhereItsOwnerSays_AndHasTheOwnersValues()
    {
        var crate = _scene.CreateGameObject("Crate");
        var shared = crate.AddComponent<SharedObject>();
        var health = crate.AddComponent<Health>();
        Begin();
        Assert.True(shared.IsMine);

        // Ala was here first: the scene's things are hers
        var ala = Meet("Ala", "a");
        Until(() => ala.Ready);
        ala.Client.Send(Message.Create(RoomProtocol.Spawn).WriteVarUInt(1).Write("scene:" + crate.Id.ToString("N")).Write((byte)RoomObjectTraits.InScene).Write(State(0, 3f)));
        Until(() => ala.Objects.Count == 1);
        ala.Client.Send(Message.Create(RoomProtocol.ObjectValue).WriteVarUInt(1).Write("Health.Points").Write("2"));
        Join("a");
        Until(() => crate.Transform.Position.X == 3f);
        Assert.Equal((false, false, 2, 1), (shared.IsMine, Room.IsHost, health.Points, health.Heard));
        Assert.Equal("Ala", shared.Owner.Name);

        ala.Client.Send(Message.Create(RoomProtocol.State).WriteVarUInt(1).Write(State(2, 5f)), DeliveryMethod.Unreliable);
        Until(() => crate.Transform.Position.X == 5f);
        ala.Client.Send(Message.Create(RoomProtocol.State).WriteVarUInt(1).Write(State(1, 4f)), DeliveryMethod.Unreliable); // late, and no news
        ala.Client.Send(Message.Create(RoomProtocol.State).WriteVarUInt(1).Write(State(3, float.NaN)), DeliveryMethod.Unreliable);
        ala.Client.Send(Message.Create(RoomProtocol.State).WriteVarUInt(1).Write((ReadOnlySpan<byte>)[9]), DeliveryMethod.Unreliable);
        Steps(20);
        Assert.Equal(5f, crate.Transform.Position.X);

        // taken, moved here, and seen there
        In(shared.Take);
        Until(() => shared.IsMine && ala.Owners[1] == Room.Me.Number);
        In(() => (crate.Transform.Position, health.Points) = (new Vector3(-1f, 0f, 0f), 1));
        Until(() => ala.X(1) == -1f && ala.ObjectValues.GetValueOrDefault("Health.Points") == "1");
        ala.Client.Send(Message.Create(RoomProtocol.State).WriteVarUInt(1).Write(State(4, 50f)), DeliveryMethod.Unreliable); // not hers anymore
        Steps(20);
        Assert.Equal(-1f, crate.Transform.Position.X);

        // she goes: the room is ours
        ala.Client.Disconnect();
        Until(() => Room.IsHost);
        Assert.True(shared.IsMine);
    }

    [Fact]
    public void Characters_ComeAndGoWithTheirPlayers_AndACoinCountsOnce()
    {
        var coin = _scene.CreateGameObject("Coin").AddComponent<SharedObject>();
        var players = _scene.CreateGameObject("Players").AddComponent<RoomPlayers>();
        (players.Server, players.RoomName, players.Player) = ($"127.0.0.1:{_port}", "b", new AssetRef(Guid.Parse(Coin)));
        players.Places = [Place(1f), Place(2f)];
        Begin();
        Until(() => players.Mine is not null);
        Assert.Equal((true, 1f, true), (Room.IsIn, players.Mine!.Transform.Position.X, players.Mine.IsMine));

        var ala = Meet("Ala", "b");
        Until(() => ala.Ready && ala.Objects.Count == 2);
        ala.Client.Send(Message.Create(RoomProtocol.Spawn).WriteVarUInt(1).Write(ala.Objects.Values.Single(w => w.StartsWith("prefab:", StringComparison.Ordinal))).Write((byte)RoomObjectTraits.Locked).Write(State(0, 2f)));
        ala.Client.Send(Message.Create(RoomProtocol.Spawn).WriteVarUInt(2).Write("prefab:nothing").Write((byte)0).Write(State(0, 2f)));
        Until(() => _scene.GameObjects.Count(g => g.Name == "Hero") == 2);
        var hers = _scene.GameObjects.Last(g => g.Name == "Hero").GetComponent<SharedObject>()!;
        Assert.Equal((false, 2f, "Ala"), (hers.IsMine, hers.Transform.Position.X, hers.Owner.Name));
        Assert.True(hers.GetComponent<Body>()!.GivesWay);
        In(hers.Take); // locked
        Steps(10);
        Assert.False(hers.IsMine);

        Task<bool>? took = null;
        ala.Client.Send(Message.Create(RoomProtocol.Remove).WriteVarUInt(ala.Objects.Single(o => o.Value.StartsWith("scene:", StringComparison.Ordinal)).Key));
        ala.Client.Tick();
        _server.TickOnce(0f);
        In(() => took = coin.Remove());
        Until(() => took!.IsCompleted);
        Assert.True(coin.IsDestroyed);
        Assert.False(Answer(took!)); // Ala was quicker

        var late = Meet("Ola", "b");
        Until(() => late.Ready);
        Assert.Contains(late.Gone, w => w.StartsWith("scene:", StringComparison.Ordinal));
        var full = Meet("Ela", "b");
        Until(() => full.Refused is not null);
        Assert.Equal(RoomRefusal.RoomFull, full.Refused);

        ala.Client.Disconnect();
        Until(() => hers.IsDestroyed);
        Assert.True(In(() => players.Mine.Remove()).IsCompleted is false);
        Until(() => players.Mine.IsDestroyed && !late.Objects.Values.Any(w => w.StartsWith("prefab:", StringComparison.Ordinal) && w != "prefab:nothing"));
    }

    [Fact]
    public void SomebodyNew_HearsOfAll_HoweverMuchItIs()
    {
        Begin();
        Join("c");
        for (var i = 0; i < 450; i++)
        {
            In(() => Room.Set($"value{i}", i));
            Steps(i % 20 == 0 ? 2 : 0);
        }

        var ala = Meet("Ala", "c");
        Until(() => ala.Values.Count > 0);
        In(() => Room.Set("value449", -1)); // while she still hears of the rest
        Until(() => ala.Ready);
        Steps(20);
        Assert.Equal((450, "0", "-1"), (ala.Values.Count, ala.Values["value0"], ala.Values["value449"]));
    }

    [Fact]
    public void NoServer_TheGameGoesOnForOne()
    {
        var players = _scene.CreateGameObject("Players").AddComponent<RoomPlayers>();
        (players.Server, players.Player) = ("no such server!:x", new AssetRef(Guid.Parse(Coin)));
        Begin();
        Until(() => players.Mine is not null);
        Assert.Equal((false, true, true), (Room.IsIn, players.Mine!.IsMine, Room.IsHost));
        Assert.NotEqual("", Room.Problem);
        Assert.True(Answer(In(() => players.Mine.Remove())));
    }

    [Theory]
    [InlineData("https://example.com/moss/index.html?room=ab&x=1", "wss://example.com/moss/room", "ab")]
    [InlineData("http://192.168.0.5:7777/", "ws://192.168.0.5:7777/room", "")]
    [InlineData("example.com", null, "")]
    [InlineData("example.com:99", null, "")]
    public void Addresses(string server, string? socket, string room)
    {
        Assert.Equal(socket, Room.SocketOf(server, browser: false)?.ToString());
        Assert.StartsWith("ws", Room.SocketOf(server, browser: true)!.Scheme, StringComparison.Ordinal);
        Assert.Equal(room, Uri.TryCreate(server, UriKind.Absolute, out var page) && page.Scheme.StartsWith("http", StringComparison.Ordinal) ? Room.RoomIn(page) : "");
    }

    [Fact]
    public async Task OnePort_GivesOutTheGame_AndNothingElse()
    {
        var folder = Directory.CreateTempSubdirectory("brls-web-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "game", "art"));
            await File.WriteAllTextAsync(Path.Combine(folder, "secret.txt"), "secret", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(folder, "game", ".hidden"), "secret", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(folder, "game", "index.html"), "<p>hello</p>", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(folder, "game", "art", "a b.json"), "{}", TestContext.Current.CancellationToken);
            using var transport = new WebSocketServerTransport { Files = new WebFiles(Path.Combine(folder, "game")) };
            var port = transport.Bind(new IPEndPoint(IPAddress.Loopback, 0)).Port;
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            using var page = await http.GetAsync("/?room=ABC", TestContext.Current.CancellationToken);
            Assert.Equal(("text/html", "<p>hello</p>"), (page.Content.Headers.ContentType!.MediaType, await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
            Assert.Equal("{}", await http.GetStringAsync("/art/a%20b.json", TestContext.Current.CancellationToken));
            var files = new WebFiles(Path.Combine(folder, "game"));
            foreach (var target in new[] { "/../secret.txt", "/%2e%2e/secret.txt", "/art/..%2f..%2fsecret.txt", "/..%5csecret.txt", "/.hidden", "/" + folder + "/secret.txt", "/art", "/none.js", "/a%00b" })
            {
                Assert.Null(files.Find(target));
            }

            using var none = await http.GetAsync("/none.js", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static byte[] State(byte number, float x)
    {
        var bytes = new byte[18];
        (bytes[0], bytes[1]) = (number, 3);
        BitConverter.TryWriteBytes(bytes.AsSpan(2), x);
        BitConverter.TryWriteBytes(bytes.AsSpan(14), Replication.QuaternionCodec.Compress(Quaternion.Identity));
        return bytes;
    }

    private GameObject Place(float x)
    {
        var place = _scene.CreateGameObject("Place");
        place.Transform.Position = new Vector3(x, 0f, 0f);
        return place;
    }

    private static bool Answer(Task<bool> done) => done.IsCompleted && done.Result;

    private Health Begin()
    {
        var game = _scene.CreateGameObject("Game").AddComponent<Health>();
        _scene.Start();
        Steps(1);
        return game;
    }

    private void Join(string room)
    {
        Task<bool>? joined = null;
        In(() => (Room.Server, joined) = ($"127.0.0.1:{_port}", null));
        In(() => joined = Room.Join(room, "Me"));
        Until(() => joined!.IsCompleted);
        Assert.True(Answer(joined!), Room.Problem);
    }

    private Other Meet(string name, string room)
    {
        var other = new Other(name, room, _port);
        _others.Add(other);
        return other;
    }

    private void In(Action action) => _scene.RunGameCode(action, "test", "test", "test");

    private T In<T>(Func<T> function)
    {
        var result = default(T);
        In(() => { result = function(); });
        return result!;
    }

    private void Until(Func<bool> done)
    {
        for (var i = 0; i < 1500 && !done(); i++)
        {
            Steps(1);
        }

        Assert.True(done(), Room.Problem);
    }

    private void Steps(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _time += 0.01;
            _scene.Update(new FrameTime(0.01f, 0.01f, _time, _time, ++_frame));
            _others.ForEach(o => o.Client.Tick());
            _server.TickOnce(0.01f);
            Thread.Sleep(2);
        }
    }

    private sealed class Other
    {
        public Other(string name, string room, int port)
        {
            Client.Connected += () => Client.Send(Message.Create(RoomProtocol.Join).Write(RoomProtocol.Version).Write(Application.GameName).Write(room).Write(name));
            Client.MessageReceived += m =>
            {
                switch (m.Id)
                {
                    case RoomProtocol.Ready:
                        Ready = true;
                        break;
                    case RoomProtocol.Refused:
                        Refused = (RoomRefusal)m.ReadByte();
                        break;
                    case RoomProtocol.Value:
                        m.ReadVarUInt();
                        Values[m.ReadString()] = m.ReadString();
                        break;
                    case RoomProtocol.Tell:
                        m.ReadVarUInt();
                        Told.Add($"{m.ReadString()} {m.ReadString()}");
                        break;
                    case RoomProtocol.Spawn:
                        var (id, owner, _, what) = (m.ReadVarUInt(), m.ReadVarUInt(), m.ReadVarUInt(), m.ReadString());
                        if (id == 0)
                        {
                            Gone.Add(what);
                            break;
                        }

                        (Objects[id], Owners[id]) = (what, owner);
                        break;
                    case RoomProtocol.Remove:
                        Objects.Remove(m.ReadVarUInt());
                        break;
                    case RoomProtocol.Owner:
                        Owners[m.ReadVarUInt()] = m.ReadVarUInt();
                        break;
                    case RoomProtocol.State:
                        States[m.ReadVarUInt()] = m.ReadBytes();
                        break;
                    case RoomProtocol.ObjectValue:
                        m.ReadVarUInt();
                        ObjectValues[m.ReadString()] = m.ReadString();
                        break;
                }
            };
            Client.Connect("127.0.0.1", port);
        }

        public GalaxyClient Client { get; } = new();

        public bool Ready { get; private set; }

        public RoomRefusal? Refused { get; private set; }

        public Dictionary<string, string> Values { get; } = [];

        public List<string> Told { get; } = [];

        public List<string> Gone { get; } = [];

        public Dictionary<uint, string> Objects { get; } = [];

        public Dictionary<uint, uint> Owners { get; } = [];

        public Dictionary<uint, byte[]> States { get; } = [];

        public Dictionary<string, string> ObjectValues { get; } = [];

        public float X(uint id) => States.TryGetValue(id, out var state) ? BitConverter.ToSingle(state, 2) : 0f;
    }

    private sealed class Prefabs : IPrefabProvider
    {
        public GameObject Instantiate(Scene scene, AssetRef prefab, Transform? parent)
        {
            var hero = scene.CreateGameObject("Hero", parent);
            hero.AddComponent<SharedObject>().CanBeTaken = false;
            hero.AddComponent<Body>();
            return hero;
        }
    }

    private sealed class Body : Component, IGivesWay
    {
        public bool GivesWay { get; set; }
    }

    private sealed class Health : Component
    {
        [Shared(nameof(Hear))]
        public int Points = 3;

        public int Heard { get; private set; }

        private void Hear() => Heard++;
    }
}
