// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>The guest assembly uses something the sandbox does not allow or support; nothing of it was loaded.</summary>
public sealed class CilVerificationException(IReadOnlyList<string> problems)
    : Exception($"The script was rejected: {string.Join(" ", problems.Take(10))}{(problems.Count > 10 ? $" (and {problems.Count - 10} more)" : "")}")
{
    public IReadOnlyList<string> Problems { get; } = problems;
}

public enum CilFaultKind
{
    /// <summary>Instructions, calls, allocations or string length over the <see cref="CilLimits"/>.</summary>
    Budget,
    NullReference,
    IndexOutOfRange,
    InvalidCast,
    Arithmetic,
    /// <summary>A host function refused its arguments.</summary>
    Argument,
    /// <summary>IL the loader could not rule out, wrong at run time (a float used as a reference).</summary>
    InvalidProgram,
    /// <summary>The guest threw an exception and did not catch it (<see cref="CilRuntimeException.GuestException"/>).</summary>
    Unhandled,
}

/// <summary>The guest failed while running: the call that faulted is abandoned; the guest's state stays as it was then.</summary>
public sealed class CilRuntimeException(CilFaultKind kind, string message, Exception? inner = null) : Exception(message, inner)
{
    public CilFaultKind Kind { get; } = kind;

    /// <summary>The guest method that faulted, filled in on the way out.</summary>
    public string? Method { get; internal set; }

    /// <summary>The guest's exception object: the one it threw, or this fault as the guest saw it (a NullReferenceException).</summary>
    public CilObject? GuestException { get; internal set; }

    /// <summary>The message without the method.</summary>
    internal string Fault => base.Message;

    public override string Message => Method is null ? base.Message : $"{base.Message} (in {Method})";
}

internal static class CilFault
{
    public static CilRuntimeException Budget(string message) => new(CilFaultKind.Budget, message);

    public static CilRuntimeException NullReference() => new(CilFaultKind.NullReference, "Object reference not set to an instance of an object.");

    public static CilRuntimeException IndexOutOfRange() => new(CilFaultKind.IndexOutOfRange, "Index was outside the bounds of the array.");

    public static CilRuntimeException InvalidCast(object? value, string target) =>
        new(CilFaultKind.InvalidCast, $"Unable to cast {Describe(value)} to {target}.");

    public static CilRuntimeException Arithmetic(ArithmeticException exception) => new(CilFaultKind.Arithmetic, exception.Message, exception);

    public static CilRuntimeException InvalidProgram(string what) => new(CilFaultKind.InvalidProgram, $"Invalid program: it {what}.");

    public static string Describe(object? value) => value switch
    {
        null => "null",
        CilObject o => o.Type.FullName,
        CilArray a => a.Element.Name + "[]",
        _ => value.GetType().FullName ?? value.GetType().Name,
    };
}
