// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Runtime.Serialization;

namespace Borealise.Engine.Modules;

/// <summary>
/// A project's primary rendering mode (<c>"profile"</c> in the .brlsproj). Exactly one per project: 2D and 3D are
/// mutually exclusive, and there is no hybrid profile. The profile decides which engine modules a project gets.
/// </summary>
public enum ProjectProfile
{
    [EnumMember(Value = "2d")]
    TwoD,

    [EnumMember(Value = "3d")]
    ThreeD,

    /// <summary>A program with an interface and no world: no sprites, physics or particles, and it draws only when something changes.</summary>
    [EnumMember(Value = "app")]
    App,
}

public static class ProjectProfiles
{
    public static IReadOnlyList<ProjectProfile> All { get; } = [ProjectProfile.TwoD, ProjectProfile.ThreeD, ProjectProfile.App];

    /// <summary>The identifier used in project files and on the command line: "2d", "3d" or "app".</summary>
    public static string Id(this ProjectProfile profile) => profile switch
    {
        ProjectProfile.TwoD => "2d",
        ProjectProfile.ThreeD => "3d",
        ProjectProfile.App => "app",
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown project profile."),
    };

    public static string DisplayName(this ProjectProfile profile) => profile switch
    {
        ProjectProfile.TwoD => "2D",
        ProjectProfile.ThreeD => "3D",
        ProjectProfile.App => "App",
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown project profile."),
    };

    /// <summary>Parses "2d", "3d" or "app" (any case); false for anything else.</summary>
    public static bool TryParse(string? text, out ProjectProfile profile)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(text, candidate.Id(), StringComparison.OrdinalIgnoreCase))
            {
                profile = candidate;
                return true;
            }
        }

        profile = default;
        return false;
    }

    /// <exception cref="FormatException">Not "2d", "3d" or "app".</exception>
    public static ProjectProfile Parse(string? text) =>
        TryParse(text, out var profile) ? profile : throw new FormatException($"Unknown project profile '{text}'; use 2d, 3d or app.");
}
