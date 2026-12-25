// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Galaxy;

/// <summary>
/// What a game and a room server say to each other. The server knows no game: it passes on what the players of one room send, and keeps
/// what somebody who comes later has to know. Values are JSON, the state of an object is bytes only the players read.
/// </summary>
public static class RoomProtocol
{
    public const byte Version = 1;

    /// <summary>Player to server: version, game, room, name. The first message.</summary>
    public const int Join = 61_001;

    /// <summary>Server to player: own number, the host's, the room, and who is there. Values and objects follow, then <see cref="Ready"/>.</summary>
    public const int Welcome = 61_002;

    /// <summary>Server to player: everything that was there before is told.</summary>
    public const int Ready = 61_003;

    /// <summary>Server to player: why there is no room (<see cref="RoomRefusal"/>).</summary>
    public const int Refused = 61_004;

    public const int Joined = 61_005;

    /// <summary>Server to players: who left, and who is the host now.</summary>
    public const int Left = 61_006;

    /// <summary>A value of the room: key, JSON; no JSON takes it away. From the server with the number of the one who set it in front.</summary>
    public const int Value = 61_007;

    /// <summary>Something said once: to (0: everybody else), name, JSON. From the server: from, name, JSON.</summary>
    public const int Tell = 61_008;

    /// <summary>A shared object: the player's own number for it, what it is, <see cref="RoomObjectTraits"/>, state. From the server: number, owner, and the same.</summary>
    public const int Spawn = 61_009;

    /// <summary>The object is gone. From the server: number, and who took it away.</summary>
    public const int Remove = 61_010;

    /// <summary>The state of an object, from its owner; unreliable.</summary>
    public const int State = 61_011;

    /// <summary>A value of an object, from its owner: number, key, JSON.</summary>
    public const int ObjectValue = 61_012;

    /// <summary>A player wants the object. From the server: number, and whose it is now.</summary>
    public const int Owner = 61_013;

    public const int MaxName = 24, MaxRoomName = 32, MaxKey = 64, MaxValue = 8 * 1024, MaxWhat = 128, MaxState = 64;

    /// <summary>A room's name as everybody writes it: capitals, letters, digits and dashes. Empty when nothing is left.</summary>
    public static string RoomName(string? written)
    {
        var name = new string([.. (written ?? "").Trim().ToUpperInvariant().Where(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-')]);
        return name.Length > MaxRoomName ? name[..MaxRoomName] : name;
    }

    /// <summary>A name for a new room that is easy to read out: no letters that look like digits.</summary>
    public static string NewRoomName() => System.Security.Cryptography.RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZ23456789", 6);
}

/// <summary>Why a player is not let in.</summary>
public enum RoomRefusal : byte
{
    None,

    /// <summary>The room has as many players as the server allows.</summary>
    RoomFull,

    /// <summary>The server has as many rooms as it allows.</summary>
    NoMoreRooms,

    /// <summary>The game and the server are of versions that do not understand each other.</summary>
    OtherVersion,

    /// <summary>What was asked for makes no sense.</summary>
    BadRequest,
}

[Flags]
public enum RoomObjectTraits : byte
{
    None = 0,

    /// <summary>It stays when its owner leaves, and becomes the host's.</summary>
    Stays = 1,

    /// <summary>Only its owner may take it away or give it up: somebody's character.</summary>
    Locked = 2,

    /// <summary>It stands in the scene itself: every player has it already.</summary>
    InScene = 4,
}
