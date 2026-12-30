// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;

namespace Borealise.Engine.GameHost;

/// <summary>
/// The game's only screen: a full-screen <see cref="GameView"/> (held as <c>android.orientation</c> says) that Vulkan draws to, its touch, keys and
/// on-screen keyboard as the game's input. The game runs on its own thread (<see cref="GameThread"/>); this activity hands it the
/// window as Android creates and destroys it.
/// </summary>
[Activity(MainLauncher = true, Theme = "@android:style/Theme.NoTitleBar.Fullscreen", ScreenOrientation = Turns,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.Navigation
        | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection
        | ConfigChanges.ColorMode | ConfigChanges.Mcc | ConfigChanges.Mnc,
    WindowSoftInputMode = SoftInput.AdjustResize | SoftInput.StateHidden, // resize tells the keyboard's size (GameView.Reveal), but alone it also opens it at the start
    LaunchMode = LaunchMode.SingleTask)]
public sealed partial class GameActivity : Activity, ISurfaceHolderCallback
{
#if BRLS_ANY_WAY
    private const ScreenOrientation Turns = ScreenOrientation.FullUser;
#elif BRLS_PORTRAIT
    private const ScreenOrientation Turns = ScreenOrientation.SensorPortrait;
#else
    private const ScreenOrientation Turns = ScreenOrientation.SensorLandscape;
#endif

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
        var pressedShift = 0f;
        view.Touch += (_, e) =>
        {
            // The picture moves as the keyboard comes and goes (GameView.Reveal), and touches are told in its space: a
            // finger that is down keeps the one it came down in, or it would seem to jump by the keyboard's height.
            if (e.Event!.ActionMasked == MotionEventActions.Down)
            {
                pressedShift = view.TranslationY;
            }

            e.Event.OffsetLocation(0f, view.TranslationY - pressedShift);
            e.Handled = _input.OnTouch(e.Event);
            if (e.Event.ActionMasked == MotionEventActions.Up)
            {
                view.Tapped();
            }
        };
        var root = new FrameLayout(this);
        root.SetBackgroundColor(Android.Graphics.Color.Black);
        root.AddView(view);
        SetContentView(root);
        WatchKeyboard(root, view);
        HideSystemBars(); // needs the content view: the window's insets controller is on its decor
        var wanted = Permissions.Wanted();
        if (wanted.Any(p => CheckSelfPermission(p) != Permission.Granted))
        {
            RequestPermissions(wanted, 1);
        }

        view.RequestFocus();

        var baseDirectory = FilesDir!.AbsolutePath;
        _game = new GameThread(() => GameData.Prepare(Assets!, baseDirectory), _input, view, code => RunOnUiThread(() =>
        {
            if (code != 0)
            {
                Android.Util.Log.Error(LogcatSink.Tag, $"The game exited with code {code}; its log is in {Path.Combine(baseDirectory, "Logs")}");
            }

            FinishAndRemoveTask();
        }));
        Borealise.Engine.Application.UrlOpener = OpenInBrowser;
        _game.Start();
    }

    private bool OpenInBrowser(Uri url)
    {
        try
        {
            using var intent = new Android.Content.Intent(Android.Content.Intent.ActionView, Android.Net.Uri.Parse(url.AbsoluteUri));
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            StartActivity(intent);
            return true;
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            return false; // a phone without a browser
        }
    }

    public override bool DispatchKeyEvent(KeyEvent? e) => (e is not null && _input.OnKey(e)) || base.DispatchKeyEvent(e);

    public override bool DispatchGenericMotionEvent(MotionEvent? ev) => (ev is not null && _input.OnMotion(ev)) || base.DispatchGenericMotionEvent(ev);

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            HideSystemBars();
        }
        else
        {
            _input.ReleasePads();
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        BackgroundService.Stop(this); // in front again: the activity keeps the process alive
    }

    protected override void OnPause()
    {
        // Only with Application.RunInBackground. Here and not in OnStop: Android gives the microphone only to a service
        // that starts while the game still shows.
        BackgroundService.StartFor(this);
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        BackgroundService.Stop(this);
        _game?.Quit();
        base.OnDestroy();
        // The game's statics live as long as the process: started again in it (or by Android making the activity anew),
        // the game would find the last run's.
        _game?.Join(TimeSpan.FromSeconds(3));
        Process.KillProcess(Process.MyPid());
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

    /// <summary>Android tells how much of the window the keyboard covers from version 11; before, by what is left visible.</summary>
    private void WatchKeyboard(FrameLayout root, GameView view)
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
        {
#pragma warning disable CA1422 // from Android 15 windows are always like this; 11 to 14 have to be told
            Window!.SetDecorFitsSystemWindows(false);
#pragma warning restore CA1422
            root.SetOnApplyWindowInsetsListener(new WindowEdges(view, (left, top, right, bottom) => _game?.SafeInsets(left, top, right, bottom)));
            return;
        }

        root.ViewTreeObserver!.GlobalLayout += (_, _) =>
        {
            using var visible = new Android.Graphics.Rect();
            root.GetWindowVisibleDisplayFrame(visible);
            var covered = root.RootView!.Height - visible.Bottom;
            view.KeyboardCovers(covered > root.RootView.Height / 5 ? covered : 0); // less is a system bar
        };
    }

    /// <summary>The keyboard, and what the phone keeps for itself: they come together, at the start and whenever one of them changes (the phone turned, a fold opened).</summary>
    private sealed class WindowEdges(GameView view, Action<int, int, int, int> safe) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            view.KeyboardCovers(insets.GetInsets(WindowInsets.Type.Ime()).Bottom);
            var kept = insets.GetInsets(WindowInsets.Type.DisplayCutout() | WindowInsets.Type.MandatorySystemGestures());
            var corner = 0;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
            {
                foreach (var place in new[] { RoundedCornerPosition.TopLeft, RoundedCornerPosition.TopRight, RoundedCornerPosition.BottomLeft, RoundedCornerPosition.BottomRight })
                {
                    corner = Math.Max(corner, insets.GetRoundedCorner((int)place)?.Radius ?? 0);
                }

                corner = (int)MathF.Ceiling(corner * 0.293f); // where a square corner touches the round one: r (1 - 1/sqrt 2)
            }

            safe(Math.Max(kept.Left, corner), Math.Max(kept.Top, corner), Math.Max(kept.Right, corner), Math.Max(kept.Bottom, corner));
            return insets;
        }
    }

    public override void OnConfigurationChanged(Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        _input.Density = Math.Max(1f, Resources!.DisplayMetrics!.Density); // another display size setting, or a fold's other screen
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
