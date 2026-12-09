// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using Borealise.Engine.BuildServer;

var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection(BuildServerOptions.Section).Get<BuildServerOptions>() ?? new BuildServerOptions();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IProcessRunner, ProcessRunner>();
builder.Services.AddSingleton(_ => new BuildStore(options.Workspace, options.KeepBuilds));
builder.Services.AddSingleton<Workspace>();
builder.Services.AddSingleton<BuildRunner>();
builder.Services.AddHttpClient<GitHubStatus>(http => http.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<BuildWorker>();
builder.Services.AddHostedService(services => services.GetRequiredService<BuildWorker>());

var app = builder.Build();
BuildEndpoints.Map(app);
app.Run();
