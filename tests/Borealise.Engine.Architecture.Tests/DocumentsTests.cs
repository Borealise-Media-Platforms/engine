// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text.RegularExpressions;

namespace Borealise.Engine.Architecture.Tests;

/// <summary>The documents rot quietly: these find links that lead nowhere, broken characters and projects nobody described.</summary>
public partial class DocumentsTests
{
    private static readonly string Root = FindRoot();

    private static readonly string[] Documents =
        [.. Directory.EnumerateFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories), .. Directory.EnumerateFiles(Root, "*.md")];

    [Fact]
    public void Links_LeadSomewhere()
    {
        var broken = new List<string>();
        foreach (var file in Documents)
        {
            foreach (Match link in Link().Matches(Code().Replace(File.ReadAllText(file), "")))
            {
                var (path, heading) = (link.Groups["path"].Value, link.Groups["heading"].Value);
                var target = path.Length == 0 ? file : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, path));
                if (!Path.Exists(target) || (heading.Length > 0 && target.EndsWith(".md", StringComparison.Ordinal) && !Headings(target).Contains(heading)))
                {
                    broken.Add($"{Path.GetRelativePath(Root, file)}: {path}{(heading.Length > 0 ? "#" + heading : "")}");
                }
            }
        }

        Assert.Empty(broken);
    }

    [Fact]
    public void Text_WasNotSavedInTheWrongEncoding() =>
        Assert.Empty(Documents.Where(f => Mangled().IsMatch(File.ReadAllText(f))).Select(f => Path.GetRelativePath(Root, f)));

    [Fact]
    public void EveryProject_IsInTheOverview()
    {
        var overview = File.ReadAllText(Path.Combine(Root, "docs", "architecture", "overview.md"));
        var missing = Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(f => Path.GetFileNameWithoutExtension(f)["Borealise.Engine.".Length..])
            .Where(name => !name.StartsWith("Browser.", StringComparison.Ordinal)) // one row for all of them
            .Where(name => !Regex.IsMatch(overview, $@"\*\*(Borealise\.Engine)?\.{Regex.Escape(name)}\*\*"));
        Assert.Empty(missing);
    }

    private static HashSet<string> Headings(string file)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match heading in Heading().Matches(Code().Replace(File.ReadAllText(file), "")))
        {
            var text = LinkText().Replace(heading.Groups[1].Value.Trim(), "$1").ToLowerInvariant();
            var slug = NotInSlugs().Replace(text, "").Replace(' ', '-');
            for (var (name, again) = (slug, 1); !found.Add(name); again++)
            {
                name = $"{slug}-{again}";
            }
        }

        return found;
    }

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Borealise.Engine.sln")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("The engine's folder was not found.");
        }

        return folder.FullName;
    }

    [GeneratedRegex(@"\]\((?![a-z]+:)(?<path>[^)\s#]*)(#(?<heading>[^)\s]+))?\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^\s*```.*?^\s*```", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex Code();

    [GeneratedRegex(@"^#+ (.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkText();

    [GeneratedRegex(@"[^\w\- ]")]
    private static partial Regex NotInSlugs();

    [GeneratedRegex("\u00e2[\u2020\u20ac\u2039\u0160]|\u0102\u2014|\u00c2\u00b0|\u00ef\u00bf\u00bd|\ufffd")]
    private static partial Regex Mangled();
}
