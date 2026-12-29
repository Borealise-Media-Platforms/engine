// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor;

/// <summary>Structured log messages shared by editor panels.</summary>
internal static partial class EditorLog
{
    [LoggerMessage(EventId = 5230, Level = LogLevel.Information, Message = "The editor draws with {Device}")]
    public static partial void GraphicsChosen(ILogger logger, string device);

    [LoggerMessage(EventId = 5231, Level = LogLevel.Warning, Message = "Graphics did not start, trying another way: {Reason}")]
    public static partial void GraphicsRetried(ILogger logger, string reason);

    [LoggerMessage(EventId = 5232, Level = LogLevel.Warning, Message = "No graphics card is used: the processor draws, so the editor and Play Mode are slow. Install or update the graphics driver. ({Device})")]
    public static partial void SoftwareGraphics(ILogger logger, string device);

    [LoggerMessage(EventId = 5200, Level = LogLevel.Error, Message = "{Action} failed")]
    public static partial void ActionFailed(ILogger logger, Exception exception, string action);

    [LoggerMessage(EventId = 5201, Level = LogLevel.Warning, Message = "{Message}")]
    public static partial void Warning(ILogger logger, string message);

    [LoggerMessage(EventId = 5202, Level = LogLevel.Information, Message = "{Message}")]
    public static partial void Info(ILogger logger, string message);

    [LoggerMessage(EventId = 5204, Level = LogLevel.Information, Message = "Imported '{Path}'")]
    public static partial void Imported(ILogger logger, string? path);

    [LoggerMessage(EventId = 5290, Level = LogLevel.Information, Message = "Applied '{GameObject}' to its prefab: {Copies} other copies updated, {Files} other files changed")]
    public static partial void PrefabApplied(ILogger logger, string gameObject, int copies, int files);

    [LoggerMessage(EventId = 5292, Level = LogLevel.Information, Message = "'{Path}' is saved. Copies updated: {Copies}, other files changed: {Files}")]
    public static partial void PrefabSaved(ILogger logger, string path, int copies, int files);

    [LoggerMessage(EventId = 5291, Level = LogLevel.Warning, Message = "The prefab of '{GameObject}' cannot point at objects of this scene, so these are empty in it, and only this copy keeps them: {Members}")]
    public static partial void PrefabLeftOutside(ILogger logger, string gameObject, string members);

    [LoggerMessage(EventId = 5205, Level = LogLevel.Information, Message = "Created prefab '{Path}' from '{GameObject}'")]
    public static partial void PrefabCreated(ILogger logger, string path, string gameObject);

    [LoggerMessage(EventId = 5206, Level = LogLevel.Information, Message = "Saved profile {Profile} in {Path} (the project predates profiles; previous file kept as .v1.bak). {Reason}")]
    public static partial void ProfileMigrated(ILogger logger, string profile, string path, string reason);

    [LoggerMessage(EventId = 5233, Level = LogLevel.Warning, Message = "{Said}")]
    public static partial void OtherEngineVersion(ILogger logger, string said);

    [LoggerMessage(EventId = 5207, Level = LogLevel.Information, Message = "Engine assemblies loaded for this {Profile} project: {Assemblies}")]
    public static partial void EngineAssembliesLoaded(ILogger logger, string profile, string assemblies);

    [LoggerMessage(EventId = 5203, Message = "Asset {Path}: {Message}")]
    public static partial void AssetDiagnostic(ILogger logger, LogLevel level, string path, string message);

    [LoggerMessage(EventId = 5208, Level = LogLevel.Warning, Message = "Could not open {File} in the external editor: {Error}")]
    public static partial void ExternalEditorFailed(ILogger logger, string file, string error);

    [LoggerMessage(EventId = 5209, Message = "{Extension}: {Message}")]
    public static partial void Extension(ILogger logger, LogLevel level, string extension, string message);

    [LoggerMessage(EventId = 5210, Level = LogLevel.Error, Message = "{Extension} failed in {Where}; it is skipped until the code reloads")]
    public static partial void ExtensionFailed(ILogger logger, Exception exception, string extension, string where);

    [LoggerMessage(EventId = 5211, Level = LogLevel.Information, Message = "Imported package {Package} {Version}: {Files} files, {Removed} old files removed, editor project created: {CreatedEditorProject}")]
    public static partial void PackageImported(ILogger logger, string package, string version, int files, int removed, bool createdEditorProject);

    [LoggerMessage(EventId = 5292, Level = LogLevel.Warning, Message = "The import of package {Package} was cut short last time and is taken back: import it again")]
    public static partial void PackageTakenBack(ILogger logger, string package);
}
