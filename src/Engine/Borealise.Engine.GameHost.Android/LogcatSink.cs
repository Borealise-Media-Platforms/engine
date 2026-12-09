// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-02.

using Android.Util;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;

namespace Borealise.Engine.GameHost;

/// <summary>The game's log in logcat (<c>adb logcat -s Borealise.Engine</c>), at the matching priority.</summary>
internal sealed class LogcatSink : ILogSink
{
    public const string Tag = "Borealise.Engine";

    public void Write(LogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var priority = entry.Level switch
        {
            LogLevel.Trace => LogPriority.Verbose,
            LogLevel.Debug => LogPriority.Debug,
            LogLevel.Information => LogPriority.Info,
            LogLevel.Warning => LogPriority.Warn,
            LogLevel.Error => LogPriority.Error,
            _ => LogPriority.Assert,
        };
        Log.WriteLine(priority, Tag, LogFormat.Line(entry));
    }
}
