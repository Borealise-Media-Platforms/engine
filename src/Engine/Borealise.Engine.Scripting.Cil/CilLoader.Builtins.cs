// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// IEnumerable&lt;T&gt; and IEnumerator&lt;T&gt;, made per type argument as built-in interfaces, so that guest iterators
/// (<c>yield return</c>) implement them and foreach runs over them. They belong to this assembly's load only.
/// </summary>
internal sealed partial class CilLoader
{
    private const string Enumerable = "System.Collections.Generic.IEnumerable`1";
    private const string Enumerator = "System.Collections.Generic.IEnumerator`1";

    private readonly Dictionary<string, CilType> _builtinGenerics = new(StringComparer.Ordinal);

    private CilType? BuiltinGeneric(GenericSig generic)
    {
        var open = generic.Definition.Name;
        if (open is not (Enumerable or Enumerator) || generic.Arguments.Length != 1)
        {
            return null;
        }

        if (_builtinGenerics.TryGetValue(generic.Name, out var known))
        {
            return known;
        }

        if (!TypeArguments(generic.Arguments))
        {
            return null;
        }

        var type = CilBuiltins.Interface(generic.Name, shared: false);
        _builtinGenerics[generic.Name] = type;
        if (open == Enumerable)
        {
            var enumerator = BuiltinGeneric(new GenericSig(new NamedSig(Enumerator, default), generic.Arguments))!;
            type.Interfaces.Add(CilBuiltins.Find("System.Collections.IEnumerable")!);
            CilBuiltins.Abstract(type, "GetEnumerator", [], CilSlot.GuestType(enumerator));
        }
        else
        {
            type.Interfaces.AddRange([CilBuiltins.Find("System.Collections.IEnumerator")!, CilBuiltins.Find("System.IDisposable")!]);
            CilBuiltins.Abstract(type, "get_Current", [], Slot(generic.Arguments[0])!);
        }

        return type;
    }
}
