// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;

namespace Borealise.Engine;

/// <summary>
/// Playing together without code: joins a <see cref="Room"/> when the scene begins and makes everybody a character. Without a server the
/// game goes on for one. The prefab needs a <see cref="SharedObject"/> with <see cref="SharedObject.CanBeTaken"/> off.
/// </summary>
[ComponentId("Borealise.Engine.RoomPlayers")]
public sealed class RoomPlayers : Component
{
    /// <summary>Where the rooms are (<see cref="Room.Server"/>). Empty: the page the game runs in, or this computer.</summary>
    [SerializeField]
    public string Server { get; set; } = "";

    /// <summary>The room to join. Empty: the one in the page's address, or a new one.</summary>
    [SerializeField]
    public string RoomName { get; set; } = "";

    [SerializeField]
    public bool JoinOnStart { get; set; } = true;

    /// <summary>Everybody's character.</summary>
    [SerializeField]
    [AssetType(AssetTypes.Prefab)]
    public AssetRef Player { get; set; }

    /// <summary>Where they appear, one after the other. Empty: where this object stands.</summary>
    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<GameObject?> Places { get; set; } = [];

    /// <summary>My character, once it is there.</summary>
    public SharedObject? Mine { get; private set; }

    /// <summary>Whether it is still looking for the room.</summary>
    public bool IsJoining { get; private set; }

    public override void Start()
    {
        if (Room.IsIn || !JoinOnStart)
        {
            Appear(); // the room was joined in a scene before this one, or a script joins later: then it asks for Appear
        }
        else
        {
            Join();
        }
    }

    /// <summary>Joins and lets the character appear, also when there is no room to join.</summary>
    public async void Join()
    {
        if (Server.Length > 0)
        {
            Room.Server = Server;
        }

        IsJoining = true;
        await Room.Join(RoomName);
        IsJoining = false;
        if (!IsDestroyed)
        {
            Appear();
        }
    }

    /// <summary>Makes my character, if there is none.</summary>
    public void Appear()
    {
        if (Player.IsNone || Mine is { IsDestroyed: false })
        {
            return;
        }

        var places = Places.Where(p => p is { IsDestroyed: false }).ToList();
        var turn = Math.Max(0, Room.Players.ToList().IndexOf(Room.Me));
        Mine = Room.Spawn(Player, places.Count == 0 ? Transform.Position : places[turn % places.Count]!.Transform.Position);
    }
}
