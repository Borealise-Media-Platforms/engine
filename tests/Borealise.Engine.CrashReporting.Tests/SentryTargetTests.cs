// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

namespace Borealise.Engine.CrashReporting.Tests;

public sealed class SentryTargetTests
{
    [Theory]
    [InlineData("https://abc123@o42.ingest.sentry.io/7", "https://o42.ingest.sentry.io/api/7/minidump/?sentry_key=abc123")]
    [InlineData("https://abc123:secret@sentry.example.com/base/9/", "https://sentry.example.com/base/api/9/minidump/?sentry_key=abc123")]
    public void ADsn_GivesSentrysMinidumpEndpoint_WithThePublicKeyOnly(string dsn, string expected) =>
        Assert.Equal(expected, new SentryTarget(dsn, "game@1", "release").MinidumpUrl?.ToString());

    [Theory]
    [InlineData("https://o42.ingest.sentry.io/7")] // no key
    [InlineData("https://abc@o42.ingest.sentry.io/")] // no project
    [InlineData("ftp://abc@host/7")]
    [InlineData("not a dsn")]
    public void SomethingElse_GivesNoEndpoint(string dsn) => Assert.Null(new SentryTarget(dsn, "game@1", "release").MinidumpUrl);

    [Fact]
    public void TheHandlerIsToldTheWholeTarget() =>
        Assert.Equal(["--sentry-dsn", "https://k@h/1", "--sentry-release", "game@1", "--sentry-environment", "release"], new SentryTarget("https://k@h/1", "game@1", "release").Arguments);
}
