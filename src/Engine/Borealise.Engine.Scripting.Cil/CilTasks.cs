// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// A guest <c>Task</c> or <c>Task&lt;T&gt;</c>. It is also the async method builder that completes it and the awaiter
/// that waits on it: the runtime's are structs around the task, and a shared reference behaves the same, since the
/// compiler only ever uses one through the state machine it belongs to.
/// </summary>
internal sealed class CilTask(CilScheduler scheduler, bool isVoid = false)
{
    private List<CilObject>? _waiting;

    /// <summary>An <c>async void</c> method's builder: nothing awaits it, so its exception faults the call.</summary>
    public bool IsVoid { get; } = isVoid;

    public bool IsCompleted { get; private set; }

    /// <summary>The state machine that resumes after each await (boxed, when the compiler made a struct).</summary>
    public CilObject? Machine { get; set; }

    private CilValue Result { get; set; }

    private CilObject? Exception { get; set; }

    public static CilTask Completed(CilScheduler scheduler, CilValue result) => new(scheduler) { IsCompleted = true, Result = result };

    public void Complete(CilValue result, CilObject? exception)
    {
        if (IsCompleted)
        {
            throw new InvalidOperationException("An attempt was made to transition a task to a final state when it had already completed.");
        }

        (IsCompleted, Result, Exception) = (true, result, exception);
        foreach (var machine in _waiting ?? [])
        {
            scheduler.Resume(machine);
        }

        _waiting = null;
    }

    /// <summary>Resumes the state machine when the task completes.</summary>
    public void OnCompleted(CilObject machine)
    {
        if (IsCompleted)
        {
            scheduler.Resume(machine);
            return;
        }

        scheduler.Hold();
        (_waiting ??= []).Add(machine);
    }

    /// <summary>The result, or the guest exception the task ended with, thrown again.</summary>
    public CilValue GetResult()
    {
        if (!IsCompleted)
        {
            // The runtime would block the thread; a module has only one, so waiting could never end.
            throw new InvalidOperationException("The task has not finished; await it instead of waiting for it.");
        }

        return Exception is { } exception ? throw new CilGuestException(exception) : Result;
    }
}

/// <summary>
/// The module's async methods: those waiting on a task, the timers of <c>Task.Delay</c> and the <c>Task.Yield</c>s
/// that resume on the next tick. The host drives it with <see cref="CilModule.Tick"/>; nothing runs on its own.
/// </summary>
internal sealed class CilScheduler(CilLimits limits)
{
    private readonly Queue<CilObject> _ready = new();
    private readonly List<CilTask> _yielded = [];
    private readonly PriorityQueue<CilTask, (double Due, long Order)> _timers = new();
    private static readonly CilMethod MoveNext = CilBuiltins.Find("System.Runtime.CompilerServices.IAsyncStateMachine")!.MethodList[0];
    private double _now;
    private long _order;
    private int _pending;

    /// <summary>One more thing waiting (a suspended method, a timer), refused past the limit.</summary>
    public void Hold()
    {
        if (++_pending > limits.MaxPendingTasks)
        {
            _pending--;
            throw CilFault.Budget($"More than {limits.MaxPendingTasks} async methods and timers waiting at once.");
        }
    }

    public void Resume(CilObject machine)
    {
        _pending = Math.Max(0, _pending - 1);
        _ready.Enqueue(machine);
    }

    public CilTask Delay(int milliseconds)
    {
        var task = new CilTask(this);
        Hold();
        _timers.Enqueue(task, (_now + (milliseconds / 1000.0), _order++));
        return task;
    }

    public CilTask Yield()
    {
        var task = new CilTask(this);
        Hold();
        _yielded.Add(task);
        return task;
    }

    /// <summary>Runs a state machine's MoveNext: <paramref name="self"/> is its address (a struct) or reference (a class).</summary>
    public static void Run(CilExecution execution, CilObject machine, CilValue self)
    {
        var moveNext = machine.Type.VirtualTable.GetValueOrDefault(MoveNext) ?? throw CilFault.InvalidProgram($"runs a {machine.Type} as an async state machine");
        execution.Call(moveNext, [self]);
    }

    public void Tick(TimeSpan elapsed, CilExecution execution)
    {
        _now += Math.Max(0, elapsed.TotalSeconds);
        var yielded = _yielded.ToArray();
        _yielded.Clear();
        foreach (var task in yielded)
        {
            _pending--;
            task.Complete(default, null);
        }

        while (_timers.TryPeek(out var timer, out var due) && due.Due <= _now)
        {
            _timers.Dequeue();
            _pending--;
            timer.Complete(default, null);
        }

        while (_ready.TryDequeue(out var machine))
        {
            Run(execution, machine, machine.Type.IsValueType ? CilExecution.This(machine) : CilValue.Ref(machine));
        }
    }
}
