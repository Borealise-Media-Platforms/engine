// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace Borealise.Engine.GameHost;

/// <summary>
/// A media-playback foreground service that runs while the game is off the screen with
/// <see cref="Borealise.Engine.Application.RunInBackground"/>: without one Android freezes the process of an app nobody sees, which
/// would stop its music and drop it from the network. Its notification brings the game back.
/// </summary>
#if BRLS_MICROPHONE
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback | ForegroundService.TypeMicrophone)]
#else
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
#endif
public sealed class BackgroundService : Service
{
    private const string Channel = "background";
    private const int NotificationId = 1;

    // Android kills an app whose service was asked for and stopped before it came to the foreground, as a quick look
    // away and back would do. So a stop meanwhile waits for it. UI thread only.
    private static bool _starting, _unwanted;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var manager = (NotificationManager)GetSystemService(NotificationService)!;
        manager.CreateNotificationChannel(new NotificationChannel(Channel, "Playing in the background", NotificationImportance.Low));
        var open = PendingIntent.GetActivity(this, 0, PackageManager!.GetLaunchIntentForPackage(PackageName!), PendingIntentFlags.Immutable);
        var label = ApplicationInfo!.LoadLabel(PackageManager);
        var mark = Resources!.GetIdentifier("ic_notification", "drawable", PackageName); // the launcher icon would be a blank square
        var notification = new Notification.Builder(this, Channel)
            .SetContentTitle(label)
            .SetContentText("Running in the background. Tap to return.")
            .SetSmallIcon(mark != 0 ? mark : Android.Resource.Drawable.IcMediaPlay)
            .SetContentIntent(open)
            .SetOngoing(true)
            .Build();
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            StartTyped(notification);
        }
        else
        {
            StartForeground(NotificationId, notification); // Android 8 and 9 have no service types
        }

        _starting = false;
        if (_unwanted)
        {
            StopSelf(); // the player was back before it started
        }

        return StartCommandResult.NotSticky; // a killed game is not restarted from here
    }

    /// <summary>With the microphone where the player allowed it: from Android 11 it is silent in the background otherwise.</summary>
    private void StartTyped(Notification notification)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && CheckSelfPermission(Android.Manifest.Permission.RecordAudio) == Android.Content.PM.Permission.Granted)
        {
            try
            {
                StartForeground(NotificationId, notification, ForegroundService.TypeMediaPlayback | ForegroundService.TypeMicrophone);
                return;
            }
            catch (Java.Lang.SecurityException ex)
            {
                // Android 14 refuses the microphone once the game is already off the screen: the music goes on without it.
                Android.Util.Log.Warn(LogcatSink.Tag, $"No microphone in the background: {ex.Message}");
            }
        }

        StartForeground(NotificationId, notification, ForegroundService.TypeMediaPlayback);
    }

    /// <summary>Starts the service when the game asked to run in the background; false when Android refused.</summary>
    public static bool StartFor(Context context)
    {
        if (!Borealise.Engine.Application.RunInBackground)
        {
            return false;
        }

        try
        {
            context.StartForegroundService(new Intent(context, typeof(BackgroundService)));
            (_starting, _unwanted) = (true, false);
            return true;
        }
        catch (ForegroundServiceStartNotAllowedException ex)
        {
            Android.Util.Log.Warn("Borealise.Engine", $"Background service not allowed, the game pauses off the screen: {ex.Message}");
            return false;
        }
    }

    public static void Stop(Context context)
    {
        if (_starting)
        {
            _unwanted = true;
            return;
        }

        context.StopService(new Intent(context, typeof(BackgroundService)));
    }
}
