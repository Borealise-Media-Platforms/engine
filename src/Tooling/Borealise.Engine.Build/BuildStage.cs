// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Build;

/// <summary>What a build is busy with, in this order; not every build has all of them.</summary>
public enum BuildStage
{
    /// <summary>The project is read and the build gets its number.</summary>
    Preparing,
    Scripts,
    Assets,

    /// <summary>The program that runs the game, with .NET and the libraries it needs.</summary>
    Program,

    /// <summary>Its code made ready for the machine, so that it starts faster.</summary>
    NativeCode,
    Packing,
    Checking,
    AndroidApp,
    TestRun,
}

public static class BuildStages
{
    public static string Name(this BuildStage stage) => stage switch
    {
        BuildStage.Program => "Game program",
        BuildStage.NativeCode => "Faster start",
        BuildStage.AndroidApp => "Android app",
        BuildStage.TestRun => "Test run",
        _ => stage.ToString(),
    };
}

/// <summary>What to do about a problem, for those that somebody new to the engine meets.</summary>
internal static class BuildAdvice
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.Ordinal)
    {
        ["BRLB102"] = "Choose another configuration in the build profile.",
        ["BRLB104"] = "Choose another output folder in the build profile: an empty one, or one that does not exist yet.",
        ["BRLB105"] = "Give the profile an executable name of its own in Project Settings > Builds.",
        ["BRLB109"] = "Choose 2D or 3D in Project Settings.",
        ["BRLB206"] = "Open the scene or prefab, find the field marked Missing, and choose another file or clear it.",
        ["BRLB222"] = "Select the model in Project and look at its import errors.",
        ["BRLB301"] = "Choose the scripts project again in Project Settings, or put the file back where it was.",
        ["BRLB409"] = "Close the game and every window or terminal that is open in its folder, then build again.",
        ["BRLB133"] = "Build Settings > Android > Create Key. Keep a copy of it: without the key nobody gets updates.",
        ["BRLB137"] = "Edit > Project Settings > Version.",
        ["BRLB138"] = "Edit > Project Settings > Version.",
        ["BRLB418"] = "Build > Publish for Android installs what is missing.",
    };

    public static string? For(string code, string message)
    {
        // Whatever the code: these two come out of any tool a build starts.
        if (message.Contains("not enough space on the disk", StringComparison.OrdinalIgnoreCase) || message.Contains("No space left on device", StringComparison.OrdinalIgnoreCase))
        {
            return "The disk is full: make room, then build again.";
        }

        if (message.Contains("NU1301", StringComparison.Ordinal) || message.Contains("Unable to load the service index", StringComparison.OrdinalIgnoreCase))
        {
            return "nuget.org does not answer, and a package is not on this computer yet. Look at the internet connection, then build again.";
        }

        return Known.GetValueOrDefault(code);
    }
}
