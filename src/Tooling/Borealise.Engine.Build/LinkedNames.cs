// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Reflection;
using Borealise.Engine.Obfuscation.Rules;
using Borealise.Engine.UI;
using Mono.Cecil;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build;

/// <summary>
/// The names of a game's code that its scenes and prefabs write as text: what the buttons of a screen call and where its values come from
/// (<see cref="UIActionLink.Method"/>, <see cref="UIValueLink.Value"/>: "Player.Restart"). The game looks them up by these names, so an
/// obfuscated build keeps them.
/// </summary>
public static class LinkedNames
{
    private const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance;

    /// <summary>Every "Component.Member" in the scenes and prefabs under <paramref name="assetsDirectory"/>, in lists and in a prefab's changes alike.</summary>
    public static IReadOnlySet<string> Read(string assetsDirectory)
    {
        var links = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(assetsDirectory, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).ToUpperInvariant() is ".BRLS" or ".BRLSPREFAB"))
        {
            try
            {
                using var reader = new JsonTextReader(new StreamReader(file)) { DateParseHandling = DateParseHandling.None };
                links.UnionWith(JToken.ReadFrom(reader).SelectTokens("$..*").OfType<JValue>()
                    .Where(v => v.Type == JTokenType.String && v.Parent is JProperty { Name: "method" or "value" })
                    .Select(v => (string)v.Value!).Where(t => t.IndexOf('.', StringComparison.Ordinal) > 0));
            }
            catch (JsonException)
            {
                // the build says what is wrong with it
            }
        }

        return links;
    }

    /// <summary>Rules that keep the names of <paramref name="components"/>, and of their members, that <paramref name="links"/> say.</summary>
    public static IReadOnlyList<PreservationRule> Rules(IReadOnlySet<string> links, IEnumerable<Type> components)
    {
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(components);
        var types = components.ToLookup(t => t.Name, StringComparer.Ordinal);
        var names = new HashSet<(Assembly Assembly, string Type, string? Member)>();
        foreach (var (component, member) in links.Select(UILinks.Split))
        {
            foreach (var type in types[component])
            {
                names.Add((type.Assembly, type.FullName!, null));
                foreach (var found in type.GetMember(member, Public).Where(m => m.DeclaringType!.Assembly == type.Assembly))
                {
                    var owner = found.DeclaringType!.IsGenericType ? found.DeclaringType.GetGenericTypeDefinition() : found.DeclaringType;
                    names.Add((type.Assembly, owner.FullName!, member));
                }
            }
        }

        return [.. names.Select(n => new PreservationRule
        {
            Assembly = n.Assembly.GetName().Name,
            Type = n.Type,
            Member = n.Member,
            Kind = n.Member is null ? "type" : "any",
            Features = ["rename"],
            ApplyToMembers = false,
            Reason = "linked in the UI Editor",
        })];
    }

    /// <summary>The names of <paramref name="rules"/> that <paramref name="assemblyFile"/> does not have. A base class may have a new name; its members are looked for there.</summary>
    internal static IReadOnlyList<string> Missing(string assemblyFile, IReadOnlyList<PreservationRule> rules, IReadOnlyDictionary<string, string> typeRenames)
    {
        using var module = ModuleDefinition.ReadModule(assemblyFile);
        TypeDefinition? Find(PreservationRule rule)
        {
            var name = rule.Type!.Replace('+', '/');
            return module.GetType(rule.Member is null ? name : typeRenames.GetValueOrDefault(name, name));
        }

        return [.. rules.Where(r => Find(r) is not { } type
                || (r.Member is { } name && !type.Methods.Any(m => m.Name == name) && !type.Fields.Any(f => f.Name == name) && !type.Properties.Any(p => p.Name == name)))
            .Select(r => r.Member is null ? r.Type! : $"{r.Type}.{r.Member}")];
    }
}
