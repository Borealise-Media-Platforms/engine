// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil;

internal static partial class CilStandardLibrary
{
    private const string Map = Generic + "Dictionary`2";
    private const string Set = Generic + "HashSet`1";

    private static void AddDictionary(CilHost host)
    {
        host.Method($"{Map}::.ctor()", c => New(c, new CilMap(c.Type!)))
            .Method($"{Map}::.ctor(System.Int32)", c => New(c, new CilMap(c.Type!)))
            .Method($"{Map}::get_Count()", c => CilValue.I4(Collection<CilMap>(c).Count))
            .Method($"{Map}::get_Keys()", c => CilValue.Ref(new CilMapView(Collection<CilMap>(c), Keys: true)))
            .Method($"{Map}::get_Values()", c => CilValue.Ref(new CilMapView(Collection<CilMap>(c), Keys: false)))
            .Method($"{Map}+KeyCollection::get_Count()", c => CilValue.I4(View(c).Map.Count))
            .Method($"{Map}+ValueCollection::get_Count()", c => CilValue.I4(View(c).Map.Count))
            .Method($"{Map}::get_Item(!0)", MapGet)
            .Method($"{Map}::set_Item(!0,!1)", c => MapPut(c, replace: true))
            .Method($"{Map}::Add(!0,!1)", c => MapPut(c, replace: false))
            .Method($"{Map}::TryAdd(!0,!1)", MapTryAdd)
            .Method($"{Map}::TryGetValue(!0,!1&)", MapTryGet)
            .Method($"{Map}::ContainsKey(!0)", c =>
            {
                var (map, key) = Keyed<CilMap>(c);
                using var busy = map.Enter();
                return CilValue.Bool(map.Values.ContainsKey(key));
            })
            .Method($"{Map}::ContainsValue(!1)", c =>
            {
                var map = Collection<CilMap>(c);
                var comparer = new CilValueComparer(map.Type.TypeArguments[1]) { Execution = c.Execution };
                var value = Element(map, c[1], 1);
                return CilValue.Bool(map.Values.Values.Any(v => comparer.Equals(v, value)));
            })
            .Method($"{Map}::Remove(!0)", c =>
            {
                var (map, key) = Keyed<CilMap>(c);
                using var busy = map.Enter();
                map.Changing(c.Execution, 0);
                return CilValue.Bool(map.Values.Remove(key));
            })
            .Method($"{Map}::Clear()", c => { var map = Collection<CilMap>(c); map.Changing(c.Execution, 0); map.Values.Clear(); return default; });

        host.Method($"{Set}::.ctor()", c => New(c, new CilSet(c.Type!)))
            .Method($"{Set}::get_Count()", c => CilValue.I4(Collection<CilSet>(c).Count))
            .Method($"{Set}::Add(!0)", c =>
            {
                var (set, value) = Keyed<CilSet>(c);
                using var busy = set.Enter();
                var added = !set.Values.Contains(value);
                if (added)
                {
                    set.Changing(c.Execution, 1);
                    set.Values.Add(value);
                }

                return CilValue.Bool(added);
            })
            .Method($"{Set}::Contains(!0)", c =>
            {
                var (set, value) = Keyed<CilSet>(c);
                using var busy = set.Enter();
                return CilValue.Bool(set.Values.Contains(value));
            })
            .Method($"{Set}::Remove(!0)", c =>
            {
                var (set, value) = Keyed<CilSet>(c);
                using var busy = set.Enter();
                set.Changing(c.Execution, 0);
                return CilValue.Bool(set.Values.Remove(value));
            })
            .Method($"{Set}::Clear()", c => { var set = Collection<CilSet>(c); set.Changing(c.Execution, 0); set.Values.Clear(); return default; });
    }

    private static CilValue MapGet(CilCall c)
    {
        var (map, key) = Keyed<CilMap>(c);
        using var busy = map.Enter();
        return map.Values.TryGetValue(key, out var value)
            ? value
            : throw new KeyNotFoundException($"The given key '{c.Display(key)}' was not present in the dictionary.");
    }

    private static CilValue MapPut(CilCall c, bool replace)
    {
        var (map, key) = Keyed<CilMap>(c);
        using var busy = map.Enter();
        var exists = map.Values.ContainsKey(key);
        if (exists && !replace)
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {c.Display(key)}");
        }

        map.Changing(c.Execution, exists ? 0 : 2);
        map.Values[key] = Element(map, c[2], 1);
        return default;
    }

    private static CilValue MapTryAdd(CilCall c)
    {
        var (map, key) = Keyed<CilMap>(c);
        using var busy = map.Enter();
        var added = !map.Values.ContainsKey(key);
        if (added)
        {
            map.Changing(c.Execution, 2);
            map.Values.Add(key, Element(map, c[2], 1));
        }

        return CilValue.Bool(added);
    }

    private static CilValue MapTryGet(CilCall c)
    {
        var (map, key) = Keyed<CilMap>(c);
        bool found;
        CilValue value;
        using (map.Enter())
        {
            found = map.Values.TryGetValue(key, out value);
        }

        c.Store(2, found ? value : map.Type.TypeArguments[1].Default());
        return CilValue.Bool(found);
    }

    private static CilMapView View(CilCall call) => call.Object(0) as CilMapView ?? throw CilFault.InvalidCast(call.Object(0), Map + "+KeyCollection");

    /// <summary>
    /// The collection and the key of an operation by key: the key stored as the key type stores it, and guest equality
    /// set to run with this call's budget.
    /// </summary>
    private static (T Collection, CilValue Key) Keyed<T>(CilCall call)
        where T : CilCollection
    {
        var collection = Collection<T>(call);
        var key = Element(collection, call[1]);
        if (!collection.Type.TypeArguments[0].IsPrimitive && key.Reference is null)
        {
            throw NullArgument("key");
        }

        (collection is CilMap map ? map.Comparer : ((CilSet)(CilCollection)collection).Comparer).Execution = call.Execution;
        return (collection, key);
    }
}
