// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Borealise.Engine.Build;

/// <summary>
/// What an Android game has to ask the player for, read from its code: the microphone when it calls <c>IAudioDevice.Capture</c>, running in
/// the background (and its notification) when it sets <c>Application.RunInBackground</c>. A game that does neither asks for nothing.
/// </summary>
/// <param name="Microphone">The code records.</param>
/// <param name="Background">The code goes on while off the screen.</param>
public readonly record struct AndroidPermissions(bool Microphone, bool Background)
{
    /// <summary>Of the game's libraries in <paramref name="scriptsOutput"/> (its own, its DLCs' and packages'; the engine's are skipped); null without code.</summary>
    public static AndroidPermissions Of(string? scriptsOutput)
    {
        var result = default(AndroidPermissions);
        if (scriptsOutput is null || !Directory.Exists(scriptsOutput))
        {
            return result;
        }

        foreach (var file in Directory.EnumerateFiles(scriptsOutput, "*.dll")
            .Where(f => !Path.GetFileName(f).StartsWith("Borealise.Engine.", StringComparison.OrdinalIgnoreCase)))
        {
            using var pe = new PEReader(File.OpenRead(file));
            try
            {
                if (!pe.HasMetadata)
                {
                    continue; // a native library
                }
            }
            catch (BadImageFormatException)
            {
                continue; // one for another system
            }

            var metadata = pe.GetMetadataReader();
            foreach (var handle in metadata.MemberReferences)
            {
                var member = metadata.GetMemberReference(handle);
                if (member.Parent.Kind != HandleKind.TypeReference)
                {
                    continue;
                }

                var type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
                var name = $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}.{metadata.GetString(member.Name)}";
                result = new AndroidPermissions(
                    result.Microphone || name is "Borealise.Engine.Audio.IAudioDevice.get_Capture" or "Borealise.Engine.Audio.IAudioCaptureSource.Open",
                    result.Background || name == "Borealise.Engine.Application.set_RunInBackground");
            }
        }

        return result;
    }

    internal IEnumerable<string> HostProperties() =>
        [$"-p:BrlsMicrophone={(Microphone ? "true" : "false")}", $"-p:BrlsBackground={(Background ? "true" : "false")}"];
}
