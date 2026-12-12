// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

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
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public sealed class BackgroundService : Service
{
    private const string Channel = "background";
    private const int NotificationId = 1;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var manager = (NotificationManager)GetSystemService(NotificationService)!;
        manager.CreateNotificationChannel(new NotificationChannel(Channel, "Playing in the background", NotificationImportance.Low));
        var open = PendingIntent.GetActivity(this, 0, PackageManager!.GetLaunchIntentForPackage(PackageName!), PendingIntentFlags.Immutable);
        var label = ApplicationInfo!.LoadLabel(PackageManager);
        var notification = new Notification.Builder(this, Channel)
            .SetContentTitle(label)
            .SetContentText("Running in the background. Tap to return.")
            .SetSmallIcon(ApplicationInfo.Icon != 0 ? ApplicationInfo.Icon : Android.Resource.Drawable.IcMediaPlay)
            .SetContentIntent(open)
            .SetOngoing(true)
            .Build();
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            StartForeground(NotificationId, notification, ForegroundService.TypeMediaPlayback);
        }
        else
        {
            StartForeground(NotificationId, notification); // Android 8 and 9 have no service types
        }
        return StartCommandResult.NotSticky; // a killed game is not restarted from here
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
            return true;
        }
        catch (ForegroundServiceStartNotAllowedException ex)
        {
            Android.Util.Log.Warn("Borealise.Engine", $"Background service not allowed, the game pauses off the screen: {ex.Message}");
            return false;
        }
    }

    public static void Stop(Context context) => context.StopService(new Intent(context, typeof(BackgroundService)));
}
