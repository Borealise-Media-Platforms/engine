# Sandboxed C#

`Borealise.Engine.Scripting.Cil` runs C# that the game does not trust (scripts in user-made worlds, mods) without giving
it the machine. The guest is compiled to an ordinary .NET assembly; the engine never loads it into the runtime.
`CilModule` reads its metadata, checks every type, signature and IL body against what the host allows, and an
interpreter runs the IL with budgets. The project references nothing but the base library (an architecture test
keeps it so).

Why an interpreter and not `AssemblyLoadContext`:

- .NET has no sandbox any more (no code access security, no AppDomains). A loaded assembly can do anything the
  process can.
- WebAssembly and ahead-of-time builds cannot load assemblies at run time at all.
- An interpreter can count instructions and allocations, so a script cannot hang or exhaust the game.

The design follows [cilbox](https://github.com/cnlohr/cilbox) (MIT, by cnlohr), a CIL emulator for Unity; the code is
our own.

## Use

```csharp
var host = CilHost.Standard()                               // object, strings, primitives' formatting, Math
    .Method("Game.World::Spawn(System.String)", c => { world.Spawn(c.String(0)); return default; });
var module = CilModule.Load(assemblyBytes, host);           // throws CilVerificationException listing every problem
var door = module.New(module.FindType("Doors.Door")!);
module.Invoke(module.FindType("Doors.Door")!.FindMethod("Open")!, CilValue.Ref(door));
```

- Guest code calls host members by their full signature: `Namespace.Type::Name(Param.Types)`; instance methods get
  `this` as the first argument. Static fields bind with `StaticField`, types the guest may name (in fields,
  casts, signatures) with `Type`.
- The binding is the allowlist. Anything the IL references that has no binding rejects the whole assembly, with the
  member named: `Game.Door::Open(): it calls System.IO.File::ReadAllText(System.String), which scripts cannot.`
- A host binding reads its arguments with `CilCall` (`Int32`, `Double`, `String`, `Object`) and returns a
  `CilValue`. Strings it makes go through `CilCall.Return`, which counts them against the budget, and arrays through `ReturnArray`.
  One that looks through a list or runs other guest code says so with `CilCall.Work(instructions)`: a loop of cheap calls to
  dear bindings would otherwise never run out. `CilCall.GuestType(i)` is a generic method's type argument.
- `CilModule.Instructions` counts what the module ran since it was loaded: the difference over a frame says what a
  script costs, alike on every machine. `CilModule.TryArguments` fits a guest's `object[]` to a method called by name.
- `CilModule` is not thread-safe: one thread calls into it.

## What a guest may do

- Classes, abstract classes, structs, enums and interfaces of its own; inheritance, virtual and interface dispatch
  (implicit and explicit), overriding `ToString`, `Equals` and `GetHashCode`, static fields and static constructors.
- Single-dimensional arrays (array initializers too), `ref`, `out` and `ref` locals, boxing, `is`, `as`, casts,
  `switch` on numbers and strings, checked and unchecked arithmetic.
- Generic classes, structs, interfaces and methods of its own, with constraints (`where T : IComparable<T>`).
  Each set of type arguments is its own type, as in the runtime: `Box<int>` and `Box<string>` keep separate statics,
  and `is Box<int>` is false for a `Box<string>`. Host generic types are usable where the host binds them.
- Delegates: lambdas and closures, method groups, local functions, its own delegate types, `Action`, `Func`,
  `Predicate` and `Comparison`, combining (`+=`, `-=`) and events. A host lets guests pass delegates to it by binding a
  method that takes one (`Api.Timer::Every(System.Action`1<System.Int32>)`); it receives a `CilCallback` and runs it
  later with `module.Invoke(callback, arguments)`, under fresh budgets. `CilHost.Delegate` names more delegate types.
- Deriving from a host base class the host names with `CilHost.BaseClass("Api.Behaviour", "Start", "Interact")`: a
  class with no fields, whose members are host bindings (`Api.Behaviour::TakeOwnership()`) that get the guest's own
  object as `this`, and whose named events are virtual `void Name()` methods that do nothing, for the guest to
  override (`base.Interact()` works too). Its constructor does nothing. This is how a game gives scripts a base class
  with its API, as Unity's `MonoBehaviour` or UdonSharp's `UdonSharpBehaviour` do.
- `throw`, `try`/`catch` (with `when` filters), `finally`, `using` and `lock`. The common exceptions are built in
  (`Exception`, `InvalidOperationException`, `ArgumentException` and its kinds, `NotSupportedException`,
  `FormatException`, `KeyNotFoundException`, the arithmetic ones and the runtime's `NullReferenceException`,
  `IndexOutOfRangeException`, `InvalidCastException`), and guest exceptions derive from them. So does
  `IDisposable`. Their messages are the runtime's own.
- Everything its host binds, and `CilHost.Standard()`: `object`, `string` (ordinal comparisons), primitives'
  `ToString` (invariant culture, so every player sees the same text), `Math` and `MathF`, interpolated strings
  (`$"{score:F1}"`, with alignment and formats), and the collections `List<T>`, `Dictionary<TKey, TValue>`,
  `HashSet<T>`, `Queue<T>` and `Stack<T>` with `foreach`. Dictionaries and sets use guest `Equals` and `GetHashCode`
  overrides; their order is the runtime's (insertion order, reused slots after removals), the same on every machine.
- LINQ over arrays, the collections and iterators: queries run when they are read and stop where the reader stops, as
  the runtime's do, and each value costs instructions. Tuples of up to seven values, named or not, with
  deconstruction, `==` and as dictionary keys, and anonymous types.
- Iterators (`yield return`, `IEnumerable<T>`, `IEnumerator<T>`, non-generic `IEnumerator`), and guest classes that
  implement those interfaces: foreach runs over them like over a collection. An endless iterator runs out of budget.
- `async` and `await` over `Task` and `Task<T>`: `Task.CompletedTask`, `Task.FromResult`, `Task.Delay(ms)`,
  `Task.Yield()` and the guest's own async methods (`async void` too). Nothing runs in the background: the host calls
  `module.Tick(elapsed)` once a frame, which advances the module's clock and resumes the methods whose awaits
  finished, under one set of fresh budgets. `Task.Yield()` resumes on the next tick, so `while (true) { ...; await
  Task.Yield(); }` is a per-frame loop. An exception escaping an `async void` method faults the call or tick that
  raised it. Blocking on a task (`Wait`, `ContinueWith`, custom awaiters) is not bound; `.Result` of an unfinished
  task throws `InvalidOperationException`, since the module's one thread could never see it finish.

## What it may not do (yet)

Rejected when the assembly loads:

| Not allowed | Why |
|---|---|
| Any member or type of another assembly without a binding | the allowlist |
| P/Invoke, `extern`, pointers, `stackalloc`, function pointers, `calli` | memory safety |
| Reflection (`typeof`, `ldtoken`), `TypedReference`, varargs | escapes the allowlist |
| Deriving from or implementing a host type (other than the built-in exceptions, `IDisposable`, the iterator interfaces and the host's `BaseClass`) | host code would call guest code |
| Generic virtual methods (`virtual void Visit<T>()`) | not supported yet |
| Host generic types the host does not bind (`Span<T>` beyond what the compiler writes for arrays, `IQueryable<T>`) | the allowlist |

## Networking

Scripts of a multiplayer world run on every player's machine; the owner of an object decides its state and the
others mirror it. `CilSyncShape` gives a game what of a guest class travels, by attributes the game names (the
loader keeps attribute names on fields and methods, `CilField.Attributes`, `CilMethod.Attributes`, and never runs
them):

```csharp
var shape = CilSyncShape.Of(type, "Game.SyncedAttribute", "Game.NetworkCallableAttribute");
byte[] state = shape.WriteState(door);                      // the owner, when its synced fields change
shape.TryReadState(mirror, state);                          // everyone else; false, and nothing changes, if malformed
byte[] call = shape.WriteCall(knock, CilValue.I4(3));       // ask for a callable method to run elsewhere
if (shape.TryReadCall(call, out var method, out var args)) module.Invoke(method!, [CilValue.Ref(door), .. args]);
```

A host binding that lets the guest ask for a call by name (`Network.CallAll(this, nameof(Knock), 3)`, with a
`params object[]`) passes the name and the array to `TryWriteCall`, which refuses arguments not exactly of the
parameters' types.

- Synced fields and callable parameters are numbers, bools, chars, enums, strings and arrays of them; anything else,
  a static callable or one returning a value rejects the shape with `CilVerificationException`.
- The bytes carry no names: both sides load the same assembly, fields go in declaration order (inherited first),
  callables by index. Strings and arrays are bounded (`maxLength`, 4,096 by default) and a length never claims more
  than the bytes left, so a hostile message cannot make the reader allocate.
- The game's transport decides who may send what: only the owner's state, calls at a bounded rate and size.

## Semantics

- Results match the runtime's exactly: the conformance tests run each guest program both compiled and interpreted,
  in Debug and Release IL, and compare. float32 arithmetic is done in single precision, as CoreCLR does; native
  integers are 64-bit on every platform.
- A guest struct is copied whenever it is stored (locals, arguments, fields, array elements), so value semantics hold.
- Each `Invoke` starts a fresh budget (`CilLimits`): instructions (1,000,000), call depth (128), values allocated
  (4,000,000, counting fields, array elements and string characters), array length and string length. Going over
  stops the call with a `CilRuntimeException` of kind `Budget`.
- Faults (null reference, index out of range, invalid cast, arithmetic, a host refusing its arguments) reach the guest
  as the matching built-in exception, which it may catch. If it does not, the call stops with a `CilRuntimeException`
  naming the guest method; an exception the guest threw and did not catch stops it with kind `Unhandled` and the
  exception object in `GuestException`. Budget faults and invalid programs are never catchable: a `catch` or a
  `finally` cannot keep a script past its limits. The module keeps its state and can be called again.
- `lock` only marks its block: a module runs on one thread. Exceptions carry no stack trace.
- Each value added to a collection counts against the allocation budget, and no collection grows past
  `MaxArrayLength`. A collection refuses to be used from inside guest code it is running (a key's `Equals` changing
  its own dictionary) with an `InvalidOperationException`: the runtime's collections could otherwise loop forever.
- `List<string>.Sort()` compares ordinally, unlike the runtime's culture-aware default.
- Filters run as the search for a handler reaches them, after the `finally` blocks inside them; the runtime runs all
  filters first. Only a filter with side effects can tell the difference.
- `GetHashCode` of a string is stable across machines (FNV-1a), unlike the runtime's randomized one, so scripts on
  different players' machines agree.

## Speed

The commonest instructions on ints, floats and references take a short path (`CilExecution.Quick`), numbered without
gaps so that finding them is one jump; anything else declines to the full switch, which defines what they do. A method's
locals and stack are used again by its next call, unless it takes the address of a local. On .NET's WebAssembly
interpreter an instruction costs about 0.15 microseconds.

## Checks before running

The loader checks, before any guest code runs:

- every token resolves to a guest member or a host binding of the right kind (a static field is never read as an
  instance field);
- every signature's counts fit in its blob before it is decoded, so a corrupt one cannot make the loader allocate
  without bound;
- generic code is checked per instantiation; at most 1,024 instantiations and 4 MB of IL with them, so generic code
  that asks for new instantiations without end (`C<T>` using `C<C<T>>`) is rejected quickly;
- every path through a method keeps a consistent stack depth, never underflows or outgrows `.maxstack`, returns
  with exactly the return value, and never runs off the end;
- local, argument and branch indexes are in range; switch tables and method sizes are bounded;
- no handler (or filter) lies inside the try block it handles, and finally and filter blocks count as calls against
  `MaxCallDepth`, so a `leave` cannot run its own finally without end;
- an explicit interface implementation has the signature of the method it implements.

The interpreter is plain managed C#: guest values live in `CilValue` slots and `CilObject` field arrays, never in raw
memory, so a wrong value kind at run time is a fault, not a corruption. A fuzz test corrupts compiled assemblies at
random and checks that nothing but `CilVerificationException` and `CilRuntimeException` ever leaves the sandbox
(`BRLS_CIL_FUZZ_ROUNDS` sets how many rounds; 1,500 per program by default; `BRLS_CIL_FUZZ_FROM` replays from a
failing round).

## Limits of this version

- At most `MaxPendingTasks` (10,000) async methods and timers wait at once; past that, `Budget`.
- `.Result` of a faulted task throws the guest's exception itself, not an `AggregateException`; a `Task<int>` passes a
  cast to `Task<string>`.
- Budgets are per call. Memory a guest keeps between calls (in static fields) is not measured yet; a host that runs
  a guest every frame should watch for growth.
- Enum values box as their underlying number: `ToString()` of a guest enum gives `6`, not `Blue`.
- `ToString` of a guest struct without an override gives its type name, as the runtime does; `GetHashCode` of such a
  struct combines its fields (the runtime's differs).
- String methods are ordinal where the runtime is culture-sensitive (`IndexOf(string)`, `StartsWith`), on purpose.
- This is a security boundary. Have it reviewed before untrusted code reaches players.
