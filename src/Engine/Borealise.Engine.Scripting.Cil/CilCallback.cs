// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// A delegate the guest made (a lambda, a method group, an event's handlers): a guest or host method and, for an
/// instance method, the object it runs on. A combined delegate holds its parts in order. Hosts receive these from guest
/// code (an <c>Action</c> passed to a host API) and call them with <see cref="CilModule.Invoke(CilCallback, ReadOnlySpan{CilValue})"/>.
/// </summary>
public sealed class CilCallback : ICilTyped
{
    internal CilCallback(string typeName, int parameterCount, object function, CilValue target, bool isVirtual)
    {
        (TypeName, ParameterCount, Function, Target, IsVirtual) = (typeName, parameterCount, function, target, isVirtual);
        Parts = [this];
    }

    private CilCallback(CilCallback first, CilCallback[] parts)
    {
        (TypeName, ParameterCount, Function, Target, IsVirtual) = (first.TypeName, first.ParameterCount, first.Function, first.Target, first.IsVirtual);
        Parts = parts;
    }

    /// <summary>The delegate type, as signatures spell it (<c>System.Action`1&lt;System.Int32&gt;</c>).</summary>
    public string TypeName { get; }

    /// <summary>How many arguments an invocation takes.</summary>
    public int ParameterCount { get; }

    /// <summary>A <see cref="CilMethod"/> or a <see cref="CilHostCall"/>.</summary>
    internal object Function { get; }

    /// <summary>The object an instance method runs on; null for a static one.</summary>
    internal CilValue Target { get; }

    /// <summary>A host instance method that guest overrides replace (<c>ldvirtftn</c> of <c>ToString</c>).</summary>
    internal bool IsVirtual { get; }

    /// <summary>The single delegates a call runs, in order: just this one unless delegates were combined.</summary>
    internal CilCallback[] Parts { get; }

    internal static CilCallback? Combine(CilCallback? first, CilCallback? second)
    {
        if (first is null || second is null)
        {
            return first ?? second;
        }

        return first.TypeName == second.TypeName
            ? new CilCallback(first, [.. first.Parts, .. second.Parts])
            : throw new ArgumentException("Delegates must be of the same type.");
    }

    /// <summary>The delegate without the last run of <paramref name="removed"/>'s parts, as Delegate.Remove does.</summary>
    internal static CilCallback? Remove(CilCallback? source, CilCallback? removed)
    {
        if (source is null || removed is null)
        {
            return source;
        }

        for (var start = source.Parts.Length - removed.Parts.Length; start >= 0; start--)
        {
            if (source.Parts.AsSpan(start, removed.Parts.Length).SequenceEqual(removed.Parts, PartComparer.Instance))
            {
                CilCallback[] rest = [.. source.Parts[..start], .. source.Parts[(start + removed.Parts.Length)..]];
                return rest.Length == 0 ? null : rest.Length == 1 ? rest[0] : new CilCallback(rest[0], rest);
            }
        }

        return source;
    }

    /// <summary>Same type, and the same methods on the same objects, in order.</summary>
    internal static bool Same(CilCallback? left, CilCallback? right) =>
        ReferenceEquals(left, right)
        || (left is not null && right is not null && left.TypeName == right.TypeName && left.Parts.AsSpan().SequenceEqual(right.Parts, PartComparer.Instance));

    /// <summary>As the runtime prints a delegate: its type, with type arguments in brackets.</summary>
    public override string ToString() => TypeName.Replace('<', '[').Replace('>', ']');

    private sealed class PartComparer : IEqualityComparer<CilCallback>
    {
        public static readonly PartComparer Instance = new();

        public bool Equals(CilCallback? x, CilCallback? y) =>
            x is not null && y is not null && Equals(x.Function, y.Function) && ReferenceEquals(x.Target.Reference, y.Target.Reference);

        public int GetHashCode(CilCallback obj) => obj.Function.GetHashCode();
    }
}
