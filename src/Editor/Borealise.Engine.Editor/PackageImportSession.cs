// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor;

/// <summary>
/// One package being imported (docs/editor/packages.md), for the ImGui dialog and the shell's alike: open the file,
/// see its plan or why it cannot be read, import it (then rebuild the scripts). Problems are in <see cref="Errors"/>.
/// </summary>
internal sealed class PackageImportSession(EditorContext context, ScriptReloadController scripts) : IDisposable
{
    private EditorPackageFile? _package;

    public EditorPackageImportPlan? Plan { get; private set; }

    /// <summary>Files the person wants as the package has them, although they changed them.</summary>
    public HashSet<string> TakeNew { get; } = [];

    public IReadOnlyList<string> Errors { get; private set; } = [];

    /// <summary>Packages in Downloads and on the Desktop, to pick from without typing a path.</summary>
    public static IEnumerable<string> Candidates()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var folder in new[] { Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }.Where(Directory.Exists))
        {
            IEnumerable<string> files;
            try
            {
                files = [.. Directory.EnumerateFiles(folder, "*" + Bundles.ContentBundleFile.Extension).Take(50)];
            }
            catch (UnauthorizedAccessException)
            {
                continue; // a folder this account cannot list has nothing to offer
            }

            foreach (var file in files.Order(StringComparer.OrdinalIgnoreCase))
            {
                yield return file;
            }
        }
    }

    public void Load(string file)
    {
        Close();
        try
        {
            _package = EditorPackageFile.Open(file);
            Plan = EditorPackageImporter.Plan(context.Session.Project, _package);
            Errors = Plan.Problems;
        }
        catch (EditorPackageException ex)
        {
            Errors = ex.Problems;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Errors = [ex.Message];
        }
    }

    /// <summary>Imports the loaded package; false (with <see cref="Errors"/>) when it failed.</summary>
    public bool Import()
    {
        try
        {
            var plan = EditorPackageImporter.Import(context.Session.Project, _package!, EngineLocation.FindRoot(), TakeNew);
            EditorLog.PackageImported(context.Logger, plan.Manifest.Name, plan.Manifest.Version, plan.Files.Count, plan.Removed.Count, plan.CreatesEditorProject);
            if (plan.CreatesScriptsProject || plan.CreatesEditorProject)
            {
                scripts.ReloadProjectSettings();
            }
            else
            {
                scripts.Rebuild();
            }

            Close();
            return true;
        }
        catch (Exception ex) when (ex is EditorPackageException or IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            EditorLog.ActionFailed(context.Logger, ex, "Importing the package");
            Errors = ex is EditorPackageException package ? package.Problems : [ex.Message];
            return false;
        }
    }

    public void Close()
    {
        _package?.Dispose();
        TakeNew.Clear();
        (_package, Plan, Errors) = (null, null, []);
    }

    public void Dispose() => Close();
}
