// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.IO.Compression;
using System.Net;
using Borealise.Engine.Build;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

public sealed class SentrySymbolsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-symbols-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Collect_TakesEverySymbolFileOutOfTheGame_AndTheGameCodesOnlyWhenNotObfuscated()
    {
        var game = Directory.CreateDirectory(Path.Combine(_root, "Package", "Dependencies", "Managed")).Parent!.Parent!.FullName;
        File.WriteAllText(Path.Combine(game, "Game.pdb"), "host");
        File.WriteAllText(Path.Combine(game, "Dependencies", "Managed", "Borealise.Engine.Runtime.pdb"), "engine");
        var scripts = Directory.CreateDirectory(Path.Combine(_root, "Scripts")).FullName;
        File.WriteAllText(Path.Combine(scripts, "Game.Code.pdb"), "code");
        var symbols = Path.Combine(_root, "Symbols");

        Assert.Equal(3, SentrySymbols.Collect(game, symbols, scripts, scriptsObfuscated: false));
        Assert.Empty(Directory.EnumerateFiles(game, "*.pdb", SearchOption.AllDirectories));
        Assert.Equal(0, SentrySymbols.Collect(game, symbols, scripts, scriptsObfuscated: true)); // emptied first, the game holds none now, and obfuscated code has no matching symbols
    }

    [Theory]
    [InlineData("https://key@o1.ingest.sentry.io/2", true)]
    [InlineData("https://o1.ingest.sentry.io/2", false)]
    [InlineData("https://key@o1.ingest.sentry.io/", false)]
    [InlineData("nope", false)]
    public void IsDsn(string dsn, bool expected) => Assert.Equal(expected, CrashReportingSettings.IsDsn(dsn));

    [Fact]
    public async Task Upload_PostsTheSymbolsAsOneZip_ToTheProjectsDebugFiles_WithTheToken()
    {
        var symbols = Directory.CreateDirectory(Path.Combine(_root, "Symbols")).FullName;
        File.WriteAllText(Path.Combine(symbols, "Game.pdb"), "host");
        var settings = new CrashReportingSettings { SentryDsn = "https://k@h/1", SentryOrg = "studio", SentryProject = "game" };
        var handler = new Recording();
        Environment.SetEnvironmentVariable(SentrySymbols.TokenVariable, "test-token");
        try
        {
            Assert.Null(await SentrySymbols.UploadAsync(settings, symbols, handler, TestContext.Current.CancellationToken));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SentrySymbols.TokenVariable, null);
        }

        Assert.Equal("https://sentry.io/api/0/projects/studio/game/files/dsyms/", handler.Url);
        Assert.Equal("Bearer test-token", handler.Authorization);
        using var zip = new ZipArchive(new MemoryStream(handler.File!));
        Assert.Equal(["Game.pdb"], zip.Entries.Select(e => e.FullName));
        Assert.Equal("BRLB411", (await SentrySymbols.UploadAsync(settings, symbols, handler, TestContext.Current.CancellationToken))?.Code); // no token: kept, not sent
    }

    [Fact]
    public async Task UploadMap_MakesTheRelease_ThenAddsTheMapAsItsFile()
    {
        var map = Path.Combine(_root, "mapping.json");
        File.WriteAllText(map, "{}");
        var settings = new CrashReportingSettings { SentryDsn = "https://k@h/1", SentryOrg = "studio", SentryProject = "game" };
        var handler = new Requests();
        Environment.SetEnvironmentVariable(SentrySymbols.TokenVariable, "test-token");
        try
        {
            Assert.Null(await SentrySymbols.UploadMapAsync(settings, "Game@1", map, handler, TestContext.Current.CancellationToken));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SentrySymbols.TokenVariable, null);
        }

        Assert.Equal(["https://sentry.io/api/0/organizations/studio/releases/", "https://sentry.io/api/0/organizations/studio/releases/Game%401/files/"], handler.Urls);
    }

    private sealed class Requests : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("Bearer test-token", request.Headers.Authorization?.ToString());
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
        }
    }

    private sealed class Recording : HttpMessageHandler
    {
        public string? Url { get; private set; }

        public string? Authorization { get; private set; }

        public byte[]? File { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            (Url, Authorization) = (request.RequestUri!.ToString(), request.Headers.Authorization!.ToString());
            var form = (MultipartFormDataContent)request.Content!;
            File = await form.Single().ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Created);
        }
    }
}
