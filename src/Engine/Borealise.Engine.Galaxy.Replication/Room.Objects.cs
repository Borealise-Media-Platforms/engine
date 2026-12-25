// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Galaxy;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

public static partial class Room
{
    private const string SceneThing = "scene:", PrefabThing = "prefab:";
    private static readonly Dictionary<uint, RoomThing> Things = [];
    private static readonly Dictionary<uint, SharedObject> Waiting = []; // sent, and the server has not said its number yet
    private static readonly HashSet<string> Gone = new(StringComparer.Ordinal);
    private static readonly Dictionary<uint, TaskCompletionSource<bool>> Removing = [];
    private static uint _token;

    /// <summary>
    /// Makes an object for everybody in the room. It belongs to you: you move it, the others see it move. The prefab needs a
    /// <see cref="SharedObject"/>. Alone it is an ordinary object.
    /// </summary>
    public static SharedObject Spawn(AssetRef prefab, Vector3 position)
    {
        var thing = Prefab.Instantiate(prefab, position);
        var shared = thing.GetComponent<SharedObject>() ?? thing.AddComponent<SharedObject>();
        shared.What = PrefabThing + prefab.Guid.ToString("N");
        if (IsIn)
        {
            Share(shared);
        }

        return shared;
    }

    /// <summary>Tells the room of an object. Alone nothing happens; <see cref="ShareScene"/> does it when a room is joined.</summary>
    internal static void Share(SharedObject shared)
    {
        if (!IsIn || shared.Thing is not null || shared.What.Length == 0 || Waiting.ContainsValue(shared))
        {
            return;
        }

        if (shared.What.StartsWith(SceneThing, StringComparison.Ordinal))
        {
            if (Gone.Contains(shared.What))
            {
                shared.GameObject.Destroy(); // somebody took it before we came
                return;
            }

            if (Things.Values.FirstOrDefault(t => t.What == shared.What) is { } known)
            {
                shared.Follow(known);
                return;
            }
        }

        Waiting[++_token] = shared;
        Send(Message.Create(RoomProtocol.Spawn).WriteVarUInt(_token).Write(shared.What).Write((byte)shared.Traits).Write((ReadOnlySpan<byte>)shared.StateNow()));
    }

    /// <summary>A room was joined or a scene begins: what stands in it is told of, and what others made appears.</summary>
    internal static void ShareScene()
    {
        if (!IsIn)
        {
            return;
        }

        foreach (var shared in SceneManager.ActiveScene.FindObjectsOfType<SharedObject>().ToArray())
        {
            if (shared.What.Length == 0 && shared.GameObject.Scene.HadAtStart(shared.GameObject))
            {
                shared.What = SceneThing + shared.GameObject.Id.ToString("N");
            }

            Share(shared);
        }

        foreach (var thing in Things.Values)
        {
            Appear(thing);
        }
    }

    internal static Task<bool> Remove(SharedObject shared)
    {
        if (shared.IsDestroyed)
        {
            return Task.FromResult(false);
        }

        if (!IsIn || shared.Thing is not { } thing)
        {
            shared.GameObject.Destroy();
            return Task.FromResult(true);
        }

        if (!Removing.TryGetValue(thing.Number, out var answer))
        {
            Removing[thing.Number] = answer = new TaskCompletionSource<bool>();
            Send(Message.Create(RoomProtocol.Remove).WriteVarUInt(thing.Number));
        }

        return answer.Task;
    }

    /// <summary>An object went away without <see cref="SharedObject.Remove"/>: its script destroyed it, or the scene is over.</summary>
    internal static void WentAway(SharedObject shared, bool withScene)
    {
        foreach (var (token, _) in Waiting.Where(w => w.Value == shared).ToArray())
        {
            Waiting[token] = null!; // its number comes later, and then it goes
        }

        if (shared.Thing is { } thing)
        {
            thing.Instance = null;
            if (IsIn && Things.ContainsKey(thing.Number) && thing.Owner == _me && !(withScene && thing.InScene))
            {
                Send(Message.Create(RoomProtocol.Remove).WriteVarUInt(thing.Number));
            }
        }
    }

    internal static bool Mine(RoomThing thing) => thing.Owner == _me;

    private static void TickObjects()
    {
        foreach (var thing in Things.Values)
        {
            if (thing.Owner == _me && thing.Instance is { IsDestroyed: false } instance)
            {
                instance.SendChanges();
            }
        }
    }

    private static void ForgetObjects()
    {
        foreach (var thing in Things.Values.Where(t => t.Instance is { IsDestroyed: false }))
        {
            var instance = thing.Instance!;
            var stays = thing.InScene || thing.Owner == _me;
            instance.Follow(null);
            if (!stays)
            {
                instance.GameObject.Destroy();
            }
        }

        Things.Clear();
        Waiting.Clear();
        Gone.Clear();
        foreach (var answer in Removing.Values)
        {
            answer.TrySetResult(false);
        }

        Removing.Clear();
    }

    private static void OnObjectMessage(Message message)
    {
        var number = message.ReadVarUInt();
        var thing = Things.GetValueOrDefault(number);
        switch (message.Id)
        {
            case RoomProtocol.Spawn:
                var (owner, token, what, traits, state) = (message.ReadVarUInt(), message.ReadVarUInt(), message.ReadString(), (RoomObjectTraits)message.ReadByte(), message.ReadBytes());
                if (!message.Failed)
                {
                    OnSpawn(number, owner, token, what, traits, state);
                }

                break;
            case RoomProtocol.State when thing is not null:
                thing.State = message.ReadBytes();
                thing.Instance?.ReceiveState(thing.State);
                break;
            case RoomProtocol.ObjectValue when thing is not null:
                var (key, json) = (message.ReadString(), message.ReadString());
                thing.Values[key] = json;
                thing.Instance?.ReceiveValue(key, json);
                break;
            case RoomProtocol.Owner when thing is not null:
                thing.Owner = message.ReadVarUInt();
                thing.Instance?.OwnerChanged();
                break;
            case RoomProtocol.Remove when thing is not null:
                var by = message.ReadVarUInt();
                Things.Remove(number);
                if (thing.InScene)
                {
                    Gone.Add(thing.What);
                }

                if (thing.Instance is { IsDestroyed: false } instance)
                {
                    instance.GameObject.Destroy();
                }

                if (Removing.Remove(number, out var answer))
                {
                    answer.TrySetResult(by == _me);
                }

                break;
        }
    }

    private static void OnSpawn(uint number, uint owner, uint token, string what, RoomObjectTraits traits, byte[] state)
    {
        if (number == 0)
        {
            Gone.Add(what);
            return;
        }

        var thing = Things[number] = new RoomThing(number, what, traits) { Owner = owner, State = state };
        if (token != 0 && Waiting.Remove(token, out var mine))
        {
            if (mine is null or { IsDestroyed: true })
            {
                Send(Message.Create(RoomProtocol.Remove).WriteVarUInt(number));
                return;
            }

            mine.Follow(thing);
            return;
        }

        if (IsIn)
        {
            Appear(thing); // else everything appears at once, when all of it is told
        }
    }

    private static void Appear(RoomThing thing)
    {
        if (thing.Instance is { IsDestroyed: false })
        {
            return;
        }

        var scene = SceneManager.ActiveScene;
        if (thing.InScene)
        {
            // Two told of it at the same time and the other was first: ours follows theirs.
            var there = scene.FindObjectsOfType<SharedObject>().FirstOrDefault(s => s.What == thing.What);
            if (there is not null)
            {
                foreach (var (token, _) in Waiting.Where(w => w.Value == there).ToArray())
                {
                    Waiting.Remove(token);
                }

                there.Follow(thing);
            }
        }
        else if (thing.What.StartsWith(PrefabThing, StringComparison.Ordinal) && Guid.TryParse(thing.What.AsSpan(PrefabThing.Length), out var prefab))
        {
            try
            {
                var made = Prefab.Instantiate(new AssetRef(prefab), SharedObject.PlaceIn(thing.State));
                var shared = made.GetComponent<SharedObject>() ?? made.AddComponent<SharedObject>();
                shared.What = thing.What;
                shared.Follow(thing);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or SerializationException)
            {
                Log.Warn($"Another player has an object this game cannot make: {ex.Message}");
            }
        }
    }
}

/// <summary>What the room knows of a shared object. It outlives the object itself: the next scene has it again.</summary>
internal sealed class RoomThing(uint number, string what, RoomObjectTraits traits)
{
    public uint Number { get; } = number;

    public string What { get; } = what;

    public RoomObjectTraits Traits { get; } = traits;

    public bool InScene => (Traits & RoomObjectTraits.InScene) != 0;

    public uint Owner { get; set; }

    public byte[] State { get; set; } = [];

    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

    public SharedObject? Instance { get; set; }
}
