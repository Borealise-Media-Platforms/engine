// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

namespace Borealise.Engine.WatchTogether.Tests;

public sealed class WatchSessionTests
{
    private static readonly WatchMedia Media = new("https://example.com/a.mp4", "A", DurationMs: 60_000);
    private static readonly Guid Host = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Owner = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Stranger = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static WatchSession New(WatchControlPolicy policy = WatchControlPolicy.HostAndOwner) =>
        new(Media, Host, Owner, policy, nowMs: 0);

    [Fact]
    public void TheHost_pausesSeekAndRates_EachBumpingTheRevision()
    {
        var session = New();
        var revision = session.State.Revision;
        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Pause), revision, 1_000, false));
        Assert.False(session.State.Playing);
        Assert.Equal(revision + 1, session.State.Revision);

        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Seek, 30_000), session.State.Revision, 2_000, false));
        Assert.Equal(30_000, session.PositionAt(9_000)); // paused: time passes, the position does not

        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Play), session.State.Revision, 2_000, false));
        Assert.Equal(31_500, session.PositionAt(3_500));

        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Rate, Rate: 2f), session.State.Revision, 3_500, false));
        Assert.Equal(35_500, session.PositionAt(5_500)); // two seconds at twice the rate
    }

    [Fact]
    public void TheOwner_controlsTheirMedia_OnlyWhenThePolicyAllows()
    {
        var open = New();
        Assert.Equal(WatchResult.Applied, open.Apply(Owner, new(WatchCommandKind.Pause), open.State.Revision, 1_000, false));

        var hostOnly = New(WatchControlPolicy.HostOnly);
        Assert.Equal(WatchResult.Refused, hostOnly.Apply(Owner, new(WatchCommandKind.Pause), hostOnly.State.Revision, 1_000, false));
        Assert.Equal(WatchResult.Applied, hostOnly.Apply(Host, new(WatchCommandKind.Pause), hostOnly.State.Revision, 1_000, false));
    }

    [Fact]
    public void AStranger_IsRefused_AndAModeratorIsNot()
    {
        var session = New(WatchControlPolicy.HostOnly);
        Assert.Equal(WatchResult.Refused, session.Apply(Stranger, new(WatchCommandKind.Pause), session.State.Revision, 1_000, false));
        Assert.Equal(WatchResult.Applied, session.Apply(Stranger, new(WatchCommandKind.Pause), session.State.Revision, 1_000, actorIsModerator: true));
    }

    [Fact]
    public void AStaleRevision_LosesToTheCommandAlreadyApplied()
    {
        var session = New();
        var stale = session.State.Revision;
        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Pause), stale, 1_000, false));
        Assert.Equal(WatchResult.Refused, session.Apply(Host, new(WatchCommandKind.Seek, 10_000), stale, 1_000, false));
        Assert.Equal(stale + 1, session.State.Revision);
    }

    [Fact]
    public void ASekStaysInsideTheMedia_AndAnOutOfRangeRateIsRefused()
    {
        var session = New();
        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Seek, -5_000), session.State.Revision, 0, false));
        Assert.Equal(0, session.State.PositionMs);
        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Seek, 99_000), session.State.Revision, 0, false));
        Assert.Equal(Media.DurationMs, session.State.PositionMs);
        Assert.Equal(WatchResult.Refused, session.Apply(Host, new(WatchCommandKind.Rate, Rate: 99f), session.State.Revision, 0, false));
        Assert.Equal(1f, session.State.Rate);
    }

    [Fact]
    public void TheOwnerLeaving_LeavesTheHostInControl()
    {
        var session = New();
        session.OwnerLeft(Owner, 5_000);
        Assert.Equal(Host, session.State.Owner);
        Assert.Equal(5_000, session.State.PositionMs); // the clock caught up before the handover
        Assert.Equal(WatchResult.Applied, session.Apply(Host, new(WatchCommandKind.Pause), session.State.Revision, 6_000, false));
    }

    [Fact]
    public void ReplacingTheMedia_startsTheNextItemFromItsBeginning()
    {
        var session = New();
        session.Apply(Host, new(WatchCommandKind.Rate, Rate: 2f), session.State.Revision, 2_000, false);
        var next = new WatchMedia("https://example.com/b.mp4", "B", DurationMs: 30_000);
        session.Replace(next, Host, Stranger, 2_000);
        Assert.Equal((next, 0L, 2f), (session.State.Media, session.State.PositionMs, session.State.Rate));
        Assert.Equal(Stranger, session.State.Owner);
    }

    [Fact]
    public void TheLength_AReportedDecoderRead_EndsTheMediaOnTime()
    {
        var session = new WatchSession(new WatchMedia("https://example.com/a.mp4", "A"), Host, Owner, WatchControlPolicy.HostAndOwner, nowMs: 0);
        session.SetDuration(10_000);
        Assert.Equal(10_000, session.State.Media.DurationMs);
        Assert.True(session.PositionAt(20_000) >= session.State.Media.DurationMs); // the room ends it from this compare
    }

    [Fact]
    public void SkipAndStop_endTheSession()
    {
        var session = New();
        Assert.Equal(WatchResult.Ended, session.Apply(Owner, new(WatchCommandKind.Skip), session.State.Revision, 0, false));
        Assert.Equal(WatchResult.Ended, session.Apply(Host, new(WatchCommandKind.Stop), session.State.Revision, 0, false));
    }

    [Theory]
    [InlineData("https://example.com/a.mp4")]
    [InlineData("http://example.com/live/a.m3u8")]
    public void AWatchableAddress_isAccepted(string source) => Assert.Null(WatchMedia.CheckSource(source));

    [Theory]
    [InlineData("")]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    [InlineData("http://127.0.0.1/a.mp4")]
    public void AnyOtherAddress_isTurnedAway(string source) => Assert.NotNull(WatchMedia.CheckSource(source));

    [Fact]
    public void AnAddressLongerThanTheLimit_isTurnedAway() =>
        Assert.NotNull(WatchMedia.CheckSource("https://example.com/" + new string('a', WatchMedia.MaxSourceLength)));
}
