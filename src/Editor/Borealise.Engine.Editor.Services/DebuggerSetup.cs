// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>What VS Code needs to stop in the game's C#: an entry in the project's <c>.vscode/launch.json</c> (Tools > Debug C#).</summary>
public static class DebuggerSetup
{
    public const string EntryName = "Borealise: attach to the editor or brls run";

    public static string FileOf(string projectFolder) => Path.Combine(projectFolder, ".vscode", "launch.json");

    /// <summary>The process is picked from a list each time: its number is another one after every start.</summary>
    public static JObject Entry() => new()
    {
        ["name"] = EntryName,
        ["type"] = "coreclr",
        ["request"] = "attach",
        ["processId"] = "${command:pickProcess}",
        ["justMyCode"] = true,
    };

    /// <summary>Adds the entry, beside whatever else is in the file.</summary>
    /// <returns>Null when it is there now; otherwise why not, with the entry to be put in by hand.</returns>
    /// <exception cref="IOException">The file could not be read or written.</exception>
    public static string? Write(string projectFolder)
    {
        var file = FileOf(projectFolder);
        JObject root;
        if (File.Exists(file))
        {
            var text = File.ReadAllText(file);
            try
            {
                root = JObject.Parse(text, new JsonLoadSettings { CommentHandling = CommentHandling.Load });
            }
            catch (JsonException)
            {
                return ByHand("launch.json cannot be read.");
            }

            if (root["configurations"] is JArray there && there.OfType<JObject>().Any(c => (string?)c["name"] == EntryName))
            {
                return null;
            }

            if (HasComments(text))
            {
                return ByHand("launch.json has comments, which would be lost."); // written again it would be somebody's file without their notes
            }
        }
        else
        {
            root = new JObject { ["version"] = "0.2.0" };
        }

        if (root["configurations"] is null)
        {
            root["configurations"] = new JArray();
        }

        if (root["configurations"] is not JArray configurations)
        {
            return ByHand("\"configurations\" in launch.json is not a list.");
        }

        configurations.Add(Entry());
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, root.ToString(Formatting.Indented) + "\n");
        return null;
    }

    private static string ByHand(string why) => $"{why} Put this into its \"configurations\":\n{Entry().ToString(Formatting.Indented)}";

    private static bool HasComments(string text)
    {
        using var reader = new JsonTextReader(new StringReader(text));
        while (reader.Read())
        {
            if (reader.TokenType == JsonToken.Comment)
            {
                return true;
            }
        }

        return false;
    }
}
