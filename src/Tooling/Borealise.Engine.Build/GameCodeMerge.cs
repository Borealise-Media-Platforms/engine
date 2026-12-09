// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using ILRepacking;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Puts a desktop game's C# code into its executable's assembly (<c>&lt;Game&gt;.dll</c>, the game host) instead of the
/// content archive: the scripts assembly (obfuscated, when the profile obfuscates) and the libraries it brings that
/// the game does not ship already are merged into the host with ILRepack. The game's types keep their namespaces; the
/// host registers their components from itself (<see cref="GamePackage.ScriptsInExecutable"/>), and the merged assembly
/// takes the scripts assembly's version.
/// </summary>
public static class GameCodeMerge
{
    /// <summary>Merges the code of <paramref name="scriptsOutput"/> (<paramref name="assemblyName"/> first) into the staged host.</summary>
    /// <returns>True when merged; false with an error diagnostic.</returns>
    public static bool Merge(string packageDirectory, string executableName, string scriptsOutput, string assemblyName, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        var host = Path.Combine(packageDirectory, executableName + ".dll");
        var managed = Path.Combine(packageDirectory, GamePackage.ManagedFolder);
        var code = Inputs(scriptsOutput, assemblyName, managed);
        var output = Directory.CreateTempSubdirectory("mnvt-merge-").FullName;
        var merged = Path.Combine(output, executableName + ".dll");
        var log = new RepackLog();
        try
        {
            var repack = new ILRepack(new RepackOptions
            {
                InputAssemblies = [host, .. code],
                OutputFile = merged,
                SearchDirectories = [managed, scriptsOutput, Path.GetDirectoryName(typeof(object).Assembly.Location)!],
                DebugInfo = File.Exists(Path.ChangeExtension(host, ".pdb")),
                Internalize = false,
                CopyAttributes = false,
                XmlDocumentation = false,
                TargetKind = ILRepack.Kind.SameAsPrimaryAssembly,
                // The executable's assembly is the game now: it carries the game's version, not the engine host's.
                Version = System.Reflection.AssemblyName.GetAssemblyName(code[0]).Version,
            }, log);
            repack.Repack();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or BadImageFormatException or ArgumentException or NotSupportedException)
        {
            diagnostics.Add(BuildDiagnostic.Error("MNVB413", $"The game's code could not be merged into {executableName}.dll: {ex.Message}{log.Errors}"));
            File.Delete(merged); // the host stays as published
            return false;
        }

        finally
        {
            if (File.Exists(merged))
            {
                File.Move(merged, host, overwrite: true);
                if (File.Exists(Path.ChangeExtension(merged, ".pdb")))
                {
                    File.Move(Path.ChangeExtension(merged, ".pdb"), Path.ChangeExtension(host, ".pdb"), overwrite: true);
                }
            }

            Directory.Delete(output, recursive: true);
        }

        return true;
    }

    /// <summary>The scripts assembly, then every other .NET assembly of the scripts' output the game does not ship (native ones are not merged).</summary>
    public static List<string> Inputs(string scriptsOutput, string assemblyName, string managedFolder)
    {
        // Only what the game's code references, itself or through a library it brings: the scripts build (dotnet build
        // -o) puts every project of its graph in that folder, engine modules the game does not use and theirs included.
        var main = Path.Combine(scriptsOutput, assemblyName + ".dll");
        var libraries = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>([main]);
        while (pending.TryDequeue(out var assembly))
        {
            foreach (var reference in BuildValidator.References(assembly))
            {
                var file = Path.Combine(scriptsOutput, reference + ".dll");
                if (!file.Equals(main, StringComparison.OrdinalIgnoreCase) && !libraries.Contains(file) && File.Exists(file)
                    && !File.Exists(Path.Combine(managedFolder, reference + ".dll")) && IsAssembly(file))
                {
                    libraries.Add(file);
                    pending.Enqueue(file);
                }
            }
        }

        return [main, .. libraries];
    }

    private static bool IsAssembly(string file)
    {
        try
        {
            return GamePackager.IsManaged(file);
        }
        catch (BadImageFormatException)
        {
            return false; // not even a PE file: a native library for another system
        }
    }

    private sealed class RepackLog : ILogger
    {
        private readonly System.Text.StringBuilder _errors = new();

        public bool ShouldLogVerbose { get; set; }

        public string Errors => _errors.Length == 0 ? "" : $"\n{_errors}";

        public void Error(string msg) => _errors.AppendLine(msg);

        public void Warn(string msg)
        {
        }

        public void Info(string msg)
        {
        }

        public void Verbose(string msg)
        {
        }
    }
}
