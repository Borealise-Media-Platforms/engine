// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia.Input;
using Borealise.Engine.Editor.Shell;
using Borealise.Engine.Platform;

namespace Borealise.Engine.Editor.Tests;

/// <summary>The Avalonia shell's parts that run without a window: keys, and the hosted engine view's frames.</summary>
public sealed class ShellTests
{
    [Fact]
    public void EveryEngineKey_HasAShellKey()
    {
        var mapped = Enum.GetValues<PhysicalKey>().Select(ShellKeys.ToEngine).ToHashSet();
        var unmapped = Enum.GetValues<Borealise.Engine.Key>().Where(k => k != Borealise.Engine.Key.Unknown).Except(mapped).ToList();
        Assert.True(unmapped.Count == 0, $"no shell key for {string.Join(", ", unmapped)}");
        Assert.Equal(Borealise.Engine.Key.Number7, ShellKeys.ToEngine(PhysicalKey.Digit7));
        Assert.Equal(Borealise.Engine.Key.Left, ShellKeys.ToEngine(PhysicalKey.ArrowLeft));
    }

    [Fact]
    public void AHostedView_AppliesInputAtTheNextFrame_AndUnloadsAtStop()
    {
        var game = new CountingLoop();
        var view = new HostedWindow(new GameWindowOptions(), null);
        view.Resize(800, 600, 1600, 1200);
        _ = view.RunAsync(game);
        Assert.Equal(1, game.Loads);

        view.Post(input => input.SetKey(Borealise.Engine.Key.A, true));
        Assert.False(view.Input.IsKeyDown(Borealise.Engine.Key.A)); // not before the frame
        Assert.True(view.Frame(0));
        Assert.True(game.SawAPressed);
        Assert.True(view.Frame(0.016));
        Assert.False(view.Input.WasKeyPressed(Borealise.Engine.Key.A)); // an edge lasts one frame

        view.Resize(400, 300, 800, 600);
        Assert.Equal((800, 600), game.Size);
        view.Stop();
        Assert.Equal(1, game.Unloads);
        Assert.False(view.Frame(0.032));
    }

    private sealed class CountingLoop : IGameLoop
    {
        private IGameWindow? _window;

        public int Loads { get; private set; }

        public int Unloads { get; private set; }

        public bool SawAPressed { get; private set; }

        public (int, int) Size { get; private set; }

        public void Load(IGameWindow window) => (_window, Loads) = (window, Loads + 1);

        public void FixedUpdate(float fixedDeltaTime)
        {
        }

        public void Update(Borealise.Engine.Core.Timing.FrameTime time) => SawAPressed |= _window!.Input.WasKeyPressed(Borealise.Engine.Key.A);

        public void Render(Borealise.Engine.Core.Timing.FrameTime time, float interpolation)
        {
        }

        public void Resize(int width, int height) => Size = (width, height);

        public void Unload() => Unloads++;
    }
}
