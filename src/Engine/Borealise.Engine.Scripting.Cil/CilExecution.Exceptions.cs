// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection.Metadata;
using System.Runtime.ExceptionServices;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// try, catch, filter, finally and fault. A guest exception travels as a <see cref="CilGuestException"/>; the
/// sandbox's own faults (a null reference, a bad index) become guest exceptions of the built-in types when a handler
/// could catch them. Budget faults are never catchable: a script cannot catch its way past its limits.
/// Finally blocks run as the exception leaves their try block; filters run as the search reaches them (the runtime
/// runs every filter before any finally, a difference only a filter with side effects can see).
/// </summary>
internal sealed partial class CilExecution
{
    private CilValue RunProtected(CilFrame frame)
    {
        Exception? pending = null;
        var pc = 0;
        while (true)
        {
            Exception? escaping = null;
            try
            {
                CilObject? caught = null;
                if (pending is not null)
                {
                    caught = GuestOf(pending);
                    var handler = FindHandler(frame, frame.Current, caught);
                    escaping = handler < 0 ? pending : null;
                    pc = handler;
                    pending = null;
                }

                if (escaping is null)
                {
                    return Execute(frame, pc, caught, CilFrameMode.Body);
                }
            }
            catch (Exception exception) when (IsCatchable(exception))
            {
                pending = exception; // raised in the body, a handler, or a finally run on the way: search from where it was
                continue;
            }

            ExceptionDispatchInfo.Throw(escaping!);
        }
    }

    private static bool IsCatchable(Exception exception) => exception switch
    {
        CilGuestException => true,
        CilRuntimeException fault => fault.Kind is not (CilFaultKind.Budget or CilFaultKind.InvalidProgram),
        ArithmeticException => true,
        _ => false,
    };

    /// <summary>The handler that catches the exception raised at <paramref name="from"/>, running finally blocks on the way; -1 if none.</summary>
    private int FindHandler(CilFrame frame, int from, CilObject exception)
    {
        var regions = frame.Method.Regions;
        for (var i = 0; i < regions.Length; i++)
        {
            var region = regions[i];
            if (!region.Protects(from))
            {
                continue;
            }

            switch (region.Kind)
            {
                case ExceptionRegionKind.Catch when region.CatchType!.IsInstance(exception):
                case ExceptionRegionKind.Filter when Filter(frame, region, exception):
                    frame.Caught[i] = exception;
                    return region.HandlerStart;
                case ExceptionRegionKind.Finally or ExceptionRegionKind.Fault:
                    Nested(frame, region.HandlerStart, null, CilFrameMode.Finally);
                    break;
            }
        }

        return -1;
    }

    private bool Filter(CilFrame frame, CilRegion region, CilObject exception)
    {
        try
        {
            return IsTrue(Nested(frame, region.FilterStart, exception, CilFrameMode.Filter));
        }
        catch (Exception thrown) when (IsCatchable(thrown))
        {
            return false; // an exception in a filter means "not this handler"
        }
    }

    /// <summary><c>leave</c>: runs the finally blocks of every try block it jumps out of, innermost first.</summary>
    private void Leave(CilFrame frame, int target)
    {
        var from = frame.Current;
        foreach (var region in frame.Method.Regions)
        {
            if (region.Kind == ExceptionRegionKind.Finally && region.Protects(from) && !region.Protects(target))
            {
                Nested(frame, region.HandlerStart, null, CilFrameMode.Finally);
            }
        }
    }

    /// <summary>A finally or filter block, run on the host's stack: it counts as a call, so nesting them has the same limit.</summary>
    private CilValue Nested(CilFrame frame, int pc, CilObject? exception, CilFrameMode mode)
    {
        if (++_depth > limits.MaxCallDepth)
        {
            _depth--;
            throw CilFault.Budget($"Calls nested deeper than {limits.MaxCallDepth} (endless recursion?).");
        }

        try
        {
            return Execute(frame, pc, exception, mode);
        }
        finally
        {
            _depth--;
        }
    }

    /// <summary>The exception the innermost catch handler around the current instruction is handling.</summary>
    private static CilObject Caught(CilFrame frame)
    {
        var regions = frame.Method.Regions;
        for (var i = 0; i < regions.Length; i++)
        {
            if (regions[i].Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter && regions[i].Handles(frame.Current) && frame.Caught[i] is { } caught)
            {
                return caught;
            }
        }

        throw CilFault.InvalidProgram("rethrows outside a catch handler");
    }

    /// <summary>The guest exception object for a thrown exception: the guest's own, or a fault as its built-in type.</summary>
    private CilObject GuestOf(Exception exception)
    {
        switch (exception)
        {
            case CilGuestException guest:
                return guest.Value;
            case CilRuntimeException { GuestException: { } converted }:
                return converted;
            case CilRuntimeException fault:
                return fault.GuestException = CilBuiltins.Create(BuiltinFor(fault.Kind, fault.InnerException), fault.Fault);
            default:
                Charge(1);
                return CilBuiltins.Create(BuiltinFor(CilFaultKind.Arithmetic, exception), exception.Message);
        }
    }

    private static string BuiltinFor(CilFaultKind kind, Exception? inner) => kind switch
    {
        CilFaultKind.NullReference => "System.NullReferenceException",
        CilFaultKind.IndexOutOfRange => "System.IndexOutOfRangeException",
        CilFaultKind.InvalidCast => "System.InvalidCastException",
        CilFaultKind.Arithmetic => inner switch
        {
            DivideByZeroException => "System.DivideByZeroException",
            OverflowException => "System.OverflowException",
            _ => "System.ArithmeticException",
        },
        CilFaultKind.Argument => inner switch
        {
            ArgumentNullException => "System.ArgumentNullException",
            ArgumentOutOfRangeException => "System.ArgumentOutOfRangeException",
            _ => "System.ArgumentException",
        },
        _ => "System.Exception",
    };
}
