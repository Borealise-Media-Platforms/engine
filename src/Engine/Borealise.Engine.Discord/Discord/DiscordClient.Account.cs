// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Discord.Sdk;

namespace Borealise.Engine.Discord;

public sealed partial class DiscordClient
{
    /// <summary>Whether the player signed in with Discord (<see cref="SignInAsync"/>) and the connection is ready.</summary>
    public bool SignedIn => _client.GetStatus() == Client.Status.Ready;

    /// <summary>
    /// Asks the player, in the Discord app (or the browser without it), to let this game see their account and friends,
    /// with PKCE: the application must be a public client (developer portal, OAuth2), and no client secret is needed.
    /// </summary>
    /// <exception cref="DiscordException">The player declined, or Discord failed.</exception>
    public Task<DiscordTokens> AuthorizeAsync()
    {
        var done = new TaskCompletionSource<DiscordTokens>(TaskCreationOptions.RunContinuationsAsynchronously);
        var verifier = _client.CreateAuthorizationCodeVerifier();
        using var args = new AuthorizationArgs();
        args.SetClientId(_application);
        args.SetScopes(Client.GetDefaultPresenceScopes());
        args.SetCodeChallenge(verifier.Challenge());
        _client.Authorize(args, (result, code, redirectUri) =>
        {
            if (Failed(result, done.TrySetException))
            {
                verifier.Dispose();
                return;
            }

            _client.GetToken(_application, code, verifier.Verifier(), redirectUri, (tokens, access, refresh, _, expiresIn, _) =>
            {
                verifier.Dispose();
                Complete(tokens, done, access, refresh, expiresIn);
            });
        });
        return done.Task;
    }

    /// <summary>New tokens for a refresh token from an earlier sign-in, without asking the player.</summary>
    /// <exception cref="DiscordException">The refresh token is no longer valid (revoked, or the access was removed).</exception>
    public Task<DiscordTokens> RefreshAsync(string refreshToken)
    {
        var done = new TaskCompletionSource<DiscordTokens>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.RefreshToken(_application, refreshToken, (result, access, refresh, _, expiresIn, _) => Complete(result, done, access, refresh, expiresIn));
        return done.Task;
    }

    /// <summary>Signs the SDK in with an access token and connects, for <see cref="Friends"/>; <see cref="SignedIn"/> once ready.</summary>
    public Task SignInAsync(string accessToken)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.UpdateToken(AuthorizationTokenType.Bearer, accessToken, result =>
        {
            if (!Failed(result, done.TrySetException))
            {
                _client.Connect();
                done.SetResult();
            }
        });
        return done.Task;
    }

    /// <summary>The signed-in player's Discord friends, those in the game first; empty before <see cref="SignedIn"/>.</summary>
    public IReadOnlyList<DiscordFriend> Friends()
    {
        if (!SignedIn)
        {
            return [];
        }

        var friends = new List<DiscordFriend>();
        foreach (var relationship in _client.GetRelationships())
        {
            using (relationship)
            {
                if (relationship.DiscordRelationshipType() != RelationshipType.Friend || relationship.User() is not { } user)
                {
                    continue;
                }

                using (user)
                {
                    using var activity = user.GameActivity();
                    friends.Add(new DiscordFriend(user.Id(), user.DisplayName(), user.Username(), user.Status() is not (StatusType.Offline or StatusType.Invisible), activity is not null));
                }
            }
        }

        return [.. friends.OrderByDescending(f => f.InGame).ThenByDescending(f => f.Online).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static void Complete(ClientResult result, TaskCompletionSource<DiscordTokens> done, string access, string refresh, int expiresIn)
    {
        if (!Failed(result, done.TrySetException))
        {
            done.SetResult(new DiscordTokens(access, refresh, expiresIn));
        }
    }

    private static bool Failed(ClientResult result, Func<Exception, bool> fail)
    {
        using (result)
        {
            if (result.Successful())
            {
                return false;
            }

            fail(new DiscordException(result.Error()));
            return true;
        }
    }
}
