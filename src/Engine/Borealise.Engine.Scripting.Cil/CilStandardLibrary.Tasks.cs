// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// async and await: Task and Task&lt;T&gt; (completed, from a result, Delay and Yield on the module's clock), their
/// awaiters, and the builders the compiler's state machines call. Await nothing else: a custom awaiter is refused.
/// </summary>
internal static partial class CilStandardLibrary
{
    private const string Tasks = "System.Threading.Tasks.";
    private const string Compiler = "System.Runtime.CompilerServices.";

    private static void AddTasks(CilHost host)
    {
        foreach (var name in new[]
        {
            Tasks + "Task", Tasks + "Task`1", Compiler + "TaskAwaiter", Compiler + "TaskAwaiter`1", Compiler + "YieldAwaitable",
            Compiler + "YieldAwaitable+YieldAwaiter", Compiler + "AsyncTaskMethodBuilder", Compiler + "AsyncTaskMethodBuilder`1", Compiler + "AsyncVoidMethodBuilder",
        })
        {
            host.Type(name, typeof(CilTask));
        }

        host.Method(Tasks + "Task::get_CompletedTask()", c => CilValue.Ref(CilTask.Completed(c.Execution.Scheduler, default)))
            .Method(Tasks + "Task::FromResult``1(!!0)", c => CilValue.Ref(CilTask.Completed(c.Execution.Scheduler, c.MethodArguments[0].Store(c[0]))))
            .Method(Tasks + "Task::Delay(System.Int32)", Delay)
            .Method(Tasks + "Task::Yield()", c => CilValue.Ref(c.Execution.Scheduler.Yield()))
            .Method(Tasks + "Task::get_IsCompleted()", c => CilValue.Bool(Task(c).IsCompleted))
            .Method(Tasks + "Task`1::get_Result()", c => Task(c).GetResult());
        foreach (var (awaitable, awaiter) in new[] { ("Task", "TaskAwaiter"), ("Task`1", "TaskAwaiter`1"), ("YieldAwaitable", "YieldAwaitable+YieldAwaiter") })
        {
            var owner = awaitable.StartsWith("Task", StringComparison.Ordinal) ? Tasks : Compiler;
            host.Method($"{owner}{awaitable}::GetAwaiter()", c => CilValue.Ref(Task(c)))
                .Method($"{Compiler}{awaiter}::get_IsCompleted()", c => CilValue.Bool(Task(c).IsCompleted))
                .Method($"{Compiler}{awaiter}::GetResult()", c => Task(c).GetResult());
        }

        foreach (var builder in new[] { "AsyncTaskMethodBuilder", "AsyncTaskMethodBuilder`1", "AsyncVoidMethodBuilder" })
        {
            var type = Compiler + builder;
            var isVoid = builder == "AsyncVoidMethodBuilder";
            host.Method($"{type}::Create()", c => CilValue.Ref(new CilTask(c.Execution.Scheduler, isVoid)))
                .Method($"{type}::Start``1(!!0&)", Start)
                .Method($"{type}::AwaitOnCompleted``2(!!0&,!!1&)", Await)
                .Method($"{type}::AwaitUnsafeOnCompleted``2(!!0&,!!1&)", Await)
                .Method($"{type}::SetStateMachine({Compiler}IAsyncStateMachine)", _ => default)
                .Method($"{type}::SetException(System.Exception)", Fail)
                .Method(builder.EndsWith("`1", StringComparison.Ordinal) ? $"{type}::SetResult(!0)" : $"{type}::SetResult()", c =>
                {
                    Task(c).Complete(c.Arguments.Length > 1 ? c.Type!.TypeArguments[0].Store(c[1]) : default, null);
                    return default;
                });
            if (!isVoid)
            {
                host.Method($"{type}::get_Task()", c => CilValue.Ref(Task(c)));
            }
        }
    }

    private static CilTask Task(CilCall call) => call.Object(0) as CilTask ?? throw CilFault.InvalidCast(call.Object(0), Tasks + "Task");

    private static CilValue Delay(CilCall call)
    {
        var milliseconds = call.Int32(0);
        return milliseconds switch
        {
            < -1 => throw new ArgumentOutOfRangeException(NullArgument("millisecondsDelay").ParamName, "The value needs to be either -1 (signifying an infinite timeout), 0, or a positive integer."),
            -1 => CilValue.Ref(new CilTask(call.Execution.Scheduler)), // never completes, as in the runtime
            0 => CilValue.Ref(CilTask.Completed(call.Execution.Scheduler, default)),
            _ => CilValue.Ref(call.Execution.Scheduler.Delay(milliseconds)),
        };
    }

    /// <summary>Start: runs the state machine's first steps now, in place.</summary>
    private static CilValue Start(CilCall call)
    {
        var machine = call.Object(1) as CilObject ?? throw CilFault.InvalidProgram("starts something other than a state machine");
        CilScheduler.Run(call.Execution, machine, machine.Type.IsValueType ? call.Raw(1) : CilValue.Ref(machine));
        return default;
    }

    /// <summary>An await that did not finish at once: the state machine (boxed the first time) resumes when the task completes.</summary>
    private static CilValue Await(CilCall call)
    {
        var builder = Task(call);
        var awaiter = call.Object(1) as CilTask ?? throw CilFault.InvalidProgram("awaits something other than a task");
        var machine = call.Object(2) as CilObject ?? throw CilFault.InvalidProgram("awaits outside a state machine");
        builder.Machine ??= machine.Type.IsValueType ? machine.Copy() : machine;
        awaiter.OnCompleted(builder.Machine);
        return default;
    }

    private static CilValue Fail(CilCall call)
    {
        var exception = call.Object(1) as CilObject ?? throw CilFault.InvalidCast(call.Object(1), "System.Exception");
        var builder = Task(call);
        if (builder.IsVoid)
        {
            throw new CilGuestException(exception); // nothing awaits an async void method: its exception is unhandled
        }

        builder.Complete(default, exception);
        return default;
    }
}
