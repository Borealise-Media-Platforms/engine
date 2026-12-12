// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-12.

using System.Runtime.InteropServices;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;

namespace Borealise.Engine.GameHost;

/// <summary>
/// The game's only screen: a full-screen <see cref="GameView"/> in landscape that Vulkan draws to, its touch, keys and
/// on-screen keyboard as the game's input. The game runs on its own thread (<see cref="GameThread"/>); this activity hands it the
/// window as Android creates and destroys it.
/// </summary>
[Activity(MainLauncher = true, Theme = "@android:style/Theme.NoTitleBar.Fullscreen", ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.Navigation,
    LaunchMode = LaunchMode.SingleTask)]
public sealed partial class GameActivity : Activity, ISurfaceHolderCallback
{
    private readonly AndroidInput _input = new();
    private GameThread? _game;
    private nint _window;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        _input.Density = Math.Max(1f, Resources!.DisplayMetrics!.Density);
        var view = new GameView(this, _input);
        view.Holder!.AddCallback(this);
        view.Touch += (_, e) => e.Handled = _input.OnTouch(e.Event!);
        SetContentView(view);
        HideSystemBars(); // needs the content view: the window's insets controller is on its decor
        // The manifest's RECORD_AUDIO is a dangerous permission: without asking at run time the microphone (voice chat)
        // never opens. Asked once at start; a refusal leaves the game without a microphone, as on a PC without one.
        // Android 13 also asks before the background service may show its notification.
        string[] wanted = Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
            ? [Android.Manifest.Permission.RecordAudio, Android.Manifest.Permission.PostNotifications]
            : [Android.Manifest.Permission.RecordAudio];
        if (wanted.Any(p => CheckSelfPermission(p) != Permission.Granted))
        {
            RequestPermissions(wanted, 1);
        }

        view.RequestFocus();

        var baseDirectory = GameData.Prepare(Assets!, FilesDir!.AbsolutePath);
        _game = new GameThread(baseDirectory, _input, view, code => RunOnUiThread(() =>
        {
            if (code != 0)
            {
                Android.Util.Log.Error(LogcatSink.Tag, $"The game exited with code {code}; its log is in {Path.Combine(baseDirectory, "Logs")}");
            }

            FinishAndRemoveTask();
        }));
        _game.Start();
    }

    public override bool DispatchKeyEvent(KeyEvent? e) => (e is not null && _input.OnKey(e)) || base.DispatchKeyEvent(e);

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            HideSystemBars();
        }
    }

    protected override void OnStart()
    {
        base.OnStart();
        BackgroundService.Stop(this); // on the screen again: the activity keeps the process alive
    }

    protected override void OnStop()
    {
        BackgroundService.StartFor(this); // only with Application.RunInBackground
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        BackgroundService.Stop(this);
        _game?.Quit();
        base.OnDestroy();
    }

    public void SurfaceCreated(ISurfaceHolder holder)
    {
        _window = ANativeWindow_fromSurface(JNIEnv.Handle, holder.Surface!.Handle);
        _game?.WindowCreated(_window);
    }

    public void SurfaceChanged(ISurfaceHolder holder, Android.Graphics.Format format, int width, int height) => _game?.WindowResized(width, height);

    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        _game?.WindowDestroyed();
        if (_window != 0)
        {
            ANativeWindow_release(_window);
            _window = 0;
        }
    }

    private void HideSystemBars()
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.R && Window!.InsetsController is { } insets)
        {
            insets.Hide(WindowInsets.Type.SystemBars());
            insets.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
        }
        else if (Build.VERSION.SdkInt >= BuildVersionCodes.Kitkat)
        {
            // Before Android 11 the flags are all there is; sticky, so a swipe from the edge only peeks at the bars.
#pragma warning disable CA1422 // the flags are what Android 8 to 10 have; later versions take the branch above
            Window!.DecorView.SystemUiFlags = SystemUiFlags.ImmersiveSticky | SystemUiFlags.Fullscreen
                | SystemUiFlags.HideNavigation | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation | SystemUiFlags.LayoutStable;
#pragma warning restore CA1422
        }
    }

    [LibraryImport("android")]
    private static partial nint ANativeWindow_fromSurface(nint env, nint surface);

    [LibraryImport("android")]
    private static partial void ANativeWindow_release(nint window);
}
