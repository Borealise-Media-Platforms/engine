// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Android.App;
using Android.OS;

#if BRLS_MICROPHONE
[assembly: UsesPermission(Android.Manifest.Permission.RecordAudio)]
#endif
#if BRLS_BACKGROUND
[assembly: UsesPermission(Android.Manifest.Permission.ForegroundService)]
[assembly: UsesPermission("android.permission.FOREGROUND_SERVICE_MEDIA_PLAYBACK")]
[assembly: UsesPermission("android.permission.POST_NOTIFICATIONS")]
#endif
#if BRLS_BACKGROUND && BRLS_MICROPHONE
[assembly: UsesPermission("android.permission.FOREGROUND_SERVICE_MICROPHONE")]
#endif

namespace Borealise.Engine.GameHost;

/// <summary>What the player is asked for at the first start: only what the game's code uses (AndroidPermissions in Borealise.Engine.Build).</summary>
internal static class Permissions
{
    /// <summary>
    /// The microphone is a dangerous permission: without asking at run time it never opens; a refusal leaves the game without one, as on a PC.
    /// Android 13 also asks before the background service may show its notification.
    /// </summary>
    public static string[] Wanted()
    {
        List<string> wanted = [];
#if BRLS_MICROPHONE
        wanted.Add(Android.Manifest.Permission.RecordAudio);
#endif
#if BRLS_BACKGROUND
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            wanted.Add(Android.Manifest.Permission.PostNotifications);
        }
#endif
        return [.. wanted];
    }
}
