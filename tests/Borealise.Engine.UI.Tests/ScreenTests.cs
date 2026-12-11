// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

public sealed class ScreenTests
{
    private static UINavigator<TestScreen> Navigator(out UIScreenRegistry<TestScreen> registry)
    {
        registry = new UIScreenRegistry<TestScreen>().Discover([typeof(ScreenTests).Assembly], new Services());
        return new UINavigator<TestScreen>(registry);
    }

    [Fact]
    public void Discovery_FindsMarkedScreensInOrder_InjectsServices_AndReportsBrokenOnes()
    {
        using var registry = new UIScreenRegistry<TestScreen>().Discover([typeof(ScreenTests).Assembly], new Services());

        Assert.Equal(["home", "rooms", "profile"], registry.Screens.Select(s => s.Id));
        Assert.Equal("Rooms", registry.Find("rooms")!.Info.Title);
        Assert.Equal("injected", ((RoomsScreen)registry.Find("rooms")!).Greeting);
        Assert.All(registry.Screens, s => Assert.Equal(UIScreenState.Ready, s.State));
        Assert.Contains(registry.Problems, p => p.Source.Contains(nameof(NeedsUnknownService), StringComparison.Ordinal));
        Assert.Contains(registry.Problems, p => p.Source.Contains(nameof(AbstractScreen), StringComparison.Ordinal));
    }

    [Fact]
    public void Rebuild_BuildsTheViewAgain_AndDisposesTheOldOne()
    {
        using var registry = new UIScreenRegistry<TestScreen>().Discover([typeof(ScreenTests).Assembly], new Services());
        var screen = registry.Find("home")!;
        var old = screen.View;
        Assert.Same(old, screen.View);

        screen.Rebuild();

        Assert.True(old.IsDisposed);
        Assert.NotSame(old, screen.View);
    }

    [Fact]
    public void Register_RefusesATakenId()
    {
        using var registry = new UIScreenRegistry<TestScreen>();
        Assert.True(registry.Register(new HomeScreen(), new UIScreenAttribute("a")));
        Assert.False(registry.Register(new HomeScreen(), new UIScreenAttribute("a")));
        Assert.Single(registry.Problems);
    }

    [Fact]
    public void Navigation_OpenPushBackClose_KeepsOneScreenActive()
    {
        var nav = Navigator(out var registry);
        using var _ = registry;
        var (home, rooms, profile) = (registry.Find("home")!, registry.Find("rooms")!, registry.Find("profile")!);

        nav.Open("rooms");
        nav.Push("profile");
        Assert.Equal([rooms, profile], nav.Stack);
        Assert.Equal((UIScreenState.Inactive, UIScreenState.Active), (rooms.State, profile.State));

        Assert.True(nav.Back());
        Assert.Same(rooms, nav.Current.Value);
        Assert.False(nav.Back()); // the root: the owner closes

        nav.Push("home");
        nav.Replace("profile");
        Assert.Equal([rooms, profile], nav.Stack);
        Assert.Equal(UIScreenState.Inactive, home.State);

        nav.Open("home");
        Assert.Equal([home], nav.Stack);
        nav.Close();
        Assert.Null(nav.Current.Value);
        Assert.Equal(2, ((RoomsScreen)rooms).Entered);
        Assert.Equal(1, ((RoomsScreen)rooms).Built); // the view is kept between shows
    }

    [Fact]
    public void Back_LetsTheScreenStepBackOnItsOwnFirst()
    {
        var nav = Navigator(out var registry);
        using var _ = registry;
        var profile = (ProfileScreen)registry.Find("profile")!;
        nav.Open("profile");
        profile.Nested = true;

        Assert.True(nav.Back());
        Assert.False(profile.Nested);
        Assert.Same(profile, nav.Current.Value);

        profile.Nested = true;
        nav.Open("profile"); // chosen again: a fresh start
        Assert.False(profile.Nested);
    }

    [Fact]
    public void ADisposedScreen_CannotBeEntered()
    {
        var nav = Navigator(out var registry);
        registry.Find("home")!.Dispose();
        Assert.Throws<InvalidOperationException>(() => nav.Open("home"));
        registry.Dispose();
    }

    public abstract class TestScreen : UIScreen;

    [UIScreen("home", Order = 0, Group = "Play")]
    public sealed class HomeScreen : TestScreen
    {
        protected override UIElement Build() => new Label { Text = "Home" };
    }

    [UIScreen("rooms", Title = "Rooms", Order = 1, Group = "Play")]
    public sealed class RoomsScreen(string greeting) : TestScreen
    {
        public string Greeting => greeting;

        public int Entered { get; private set; }

        public int Built { get; private set; }

        protected override UIElement Build()
        {
            Built++;
            return new Label { Text = greeting };
        }

        protected override void OnEnter()
        {
            Entered++;
            _ = View;
        }
    }

    [UIScreen("profile", Order = 2, Hidden = true)]
    public sealed class ProfileScreen : TestScreen
    {
        public bool Nested { get; set; }

        public override bool OnBack()
        {
            var was = Nested;
            Nested = false;
            return was;
        }

        public override void OnChosen() => Nested = false;

        protected override UIElement Build() => new Label { Text = "Profile" };
    }

    [UIScreen("broken", Order = 3)]
    public sealed class NeedsUnknownService(Uri address) : TestScreen
    {
        protected override UIElement Build() => new Label { Text = address.ToString() };
    }

    [UIScreen("abstract", Order = 4)]
    public abstract class AbstractScreen : TestScreen;

    private sealed class Services : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(string) ? "injected" : null;
    }
}
