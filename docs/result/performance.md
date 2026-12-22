# Performance

[Back to the Result overview](../../src/Result/README.md)

These facts are checked by tests (`PerformanceTests`, `ExtensionReceiverTests`), not just stated:

- `Result` is exactly the size of one reference; `Result<T>` is `T` plus one reference.
- Creating results, `Map`, `Bind`, `Ensure`, `Tap`, `MapError` and `Match` on the success path allocate **0 bytes** when the
  delegates are `static` lambdas (measured with `GC.GetAllocatedBytesForCurrentThread`).
- An already completed `Task` or `ValueTask` receiver takes a synchronous fast path without a state machine,
  and a synchronous receiver with a `Task`/`ValueTask` delegate hands back the task of the delegate
  for `Bind`, `Match` and `OrElse` with an alternative operation.
- On an already completed `Task`, a step that leaves the result as it was hands back the task it received and allocates nothing:
  `Ensure` that passes or meets a failure (with a predicate or with an operation), `Tap`, `TapError`, `MapError`,
  `OrElse` on a result it does not change (`CompletedTaskReuseTests`). `Map` and `Bind` never do, because they can change the value.
- On an already completed `Task`, a step that ends in a **successful result without a value** (for example `Bind` to an
  operation that returns a `Result`) hands out one shared completed task instead of allocating a new one (`PerformanceTests`).
  A result with a value is a different task for every value, so it cannot be shared.
- A ready-made error is one object: `Error.Create`, `Unavailable`, `Timeout` and `FromException` each allocate exactly one `Error`,
  and read the message of an exception once (`ErrorAllocationTests`).
- Receivers are passed **by value**, not by `in`, on purpose. `in` is faster when a result is read from a field,
  but a chain passes the result of the previous call (a temporary), whose address then has to be taken, which forces it into memory.
  In the `ParameterPassing` benchmark a four-step chain over a `Result<int>` took 0.43 ns by value and 0.55 ns with `in`,
  and a chain over a 72-byte `Result<T>` took 4.3 ns by value and 2.7 ns with `in`. `ExtensionReceiverTests` keeps the receivers by value.
- Each public method checks its delegate and `Task` arguments for `null` up front (an inlined branch).
  On the async chains this cost about 0.5 ns per call (roughly 5-8 % of a 24 ns chain) when measured with and without the checks,
  in exchange for an `ArgumentNullException` at the call instead of a `NullReferenceException` later, or never, depending on the data.

## Benchmarks against the other libraries

`benchmarks/Result.Benchmarks` runs the same scenarios against eight other libraries, with this library as the baseline in every table:
CSharpFunctionalExtensions 3.7.0, FluentResults 4.0.0, ErrorOr 2.1.1, Ardalis.Result 10.1.0, LanguageExt 4.4.9 (`Fin<A>`),
Funcky 4.1.0 (`Result<T>`), Optional 4.0.0 (`Option<T, TException>`) and OneOf 3.0.271 (a union, written as `OneOf<T, Error<string>>`).
The libraries are described in the [comparison](comparison.md). **Treat the numbers as indicative, not as a verdict.**
The caveats are at the end of this section; read them before you quote a cell.

Every scenario exists twice: with a **value type** (`int`) and with a **reference type** (a `Customer` class, from which the chain takes the name, a `string`,
and carries it on). The chains never allocate a new payload, so the allocation columns show what the result type costs and not what the payload costs.

**How to read a cell:** `5.71 ns, 0 B (1.1×)` is the mean time per operation, the bytes allocated per operation,
and the time relative to this library (smaller than `1.0×` means faster than this library). The ratio is left out when this library's own time is below 0.5 ns,
as a ratio of such small numbers says nothing. The measurement setup: BenchmarkDotNet 0.15.8, .NET 10.0.15, an Intel Core Ultra 7 265H, Windows 11,
the in-process toolchain, 5 warm-up and 10 measured iterations of 100 ms per benchmark, one full run on 2026-12-21.
The tables *Creating a failure*, *Code that can throw, turned into a result* and *Combining results* are from a second full run later the same day,
after the library had been optimized for them; the other tables are from the first run.

**What "nearest equivalent" means.** The chains are written the way a user of each library would write them, with the closest operations it has:

- A library without `Ensure` (FluentResults, Ardalis.Result, LanguageExt, Funcky, OneOf) does the check in a `Bind` step (or, for OneOf, in `Match`).
  OneOf has only `MapT0` and `Match`, so its chains are written with `Match`.
- A library without extension methods for `Task<Result<T>>` or `ValueTask<Result<T>>` is measured the way its user must write it: **await first,
  then run the synchronous chain** (LanguageExt, Optional and OneOf for both; FluentResults, Ardalis.Result and ErrorOr for `ValueTask`).
  Funcky has `Select` and `SelectMany` for both since 4.1.0 and is measured with them, the check being a `SelectMany` step.
  In the scenario with an asynchronous step after a synchronous result, every library except this one,
  CSharpFunctionalExtensions and ErrorOr is measured that way (Funcky has no method for a plain `Result<T>` with an asynchronous delegate).
  The same style is shown for this library as an extra row, so the two ways can be compared.
- A library without a `Try` wrapper (ErrorOr, Ardalis.Result, OneOf, Optional) is measured with the `try`/`catch` its user would write.
- Errors exist in advance (a static field or a literal) unless the scenario says it creates them. Delegates are `static` lambdas.

The code is in the repository. If you think a chain is written unfairly for a library, say so: it is a judgment, not a measurement.

### Synchronous chain, every step succeeds

Four steps: `Map`, `Ensure`, `Bind`, `Match`.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 4.60 ns, 0 B | 5.21 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 5.32 ns, 0 B (1.2×) | 8.45 ns, 0 B (1.6×) |
| FluentResults 4.0.0 | 143 ns, 1104 B (31×) | 150 ns, 1104 B (29×) |
| ErrorOr 2.1.1 | 5.34 ns, 0 B (1.2×) | 6.14 ns, 0 B (1.2×) |
| Ardalis.Result 10.1.0 | 21.6 ns, 256 B (4.7×) | 25.1 ns, 288 B (4.8×) |
| LanguageExt 4.4.9 `Fin<A>` | 15.1 ns, 0 B (3.3×) | 16.8 ns, 0 B (3.2×) |
| Funcky 4.1.0 `Result<T>` | 6.02 ns, 0 B (1.3×) | 9.05 ns, 0 B (1.7×) |
| Optional 4.0.0 `Option<T, TException>` | 8.91 ns, 24 B (1.9×) | 8.92 ns, 24 B (1.7×) |
| OneOf 3.0.271 | 5.50 ns, 0 B (1.2×) | 6.91 ns, 0 B (1.3×) |

### Synchronous chain, a step fails

The same chain, but the check fails, so the later steps are skipped and the error is matched.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 3.86 ns, 0 B | 4.08 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 7.82 ns, 0 B (2.0×) | 7.79 ns, 0 B (1.9×) |
| FluentResults 4.0.0 | 163 ns, 1200 B (42×) | 173 ns, 1200 B (42×) |
| ErrorOr 2.1.1 | 16.8 ns, 88 B (4.4×) | 18.2 ns, 88 B (4.5×) |
| Ardalis.Result 10.1.0 | 39.6 ns, 320 B (10×) | 40.7 ns, 352 B (10×) |
| LanguageExt 4.4.9 `Fin<A>` | 26.0 ns, 0 B (6.7×) | 20.2 ns, 0 B (5.0×) |
| Funcky 4.1.0 `Result<T>` | 7.05 ns, 0 B (1.8×) | 8.17 ns, 0 B (2.0×) |
| Optional 4.0.0 `Option<T, TException>` | 10.7 ns, 24 B (2.8×) | 10.4 ns, 24 B (2.6×) |
| OneOf 3.0.271 | 6.53 ns, 0 B (1.7×) | 6.50 ns, 0 B (1.6×) |

### Synchronous chain of eight steps

`Map`, `Ensure`, `Bind`, `Map`, `Ensure`, `Bind`, `Map`, `Match`: does the cost grow with the number of steps?

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 9.13 ns, 0 B | 11.1 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 11.9 ns, 0 B (1.3×) | 14.6 ns, 0 B (1.3×) |
| FluentResults 4.0.0 | 332 ns, 2256 B (36×) | 343 ns, 2256 B (31×) |
| ErrorOr 2.1.1 | 11.9 ns, 0 B (1.3×) | 13.8 ns, 0 B (1.3×) |
| Ardalis.Result 10.1.0 | 39.7 ns, 448 B (4.3×) | 48.0 ns, 504 B (4.3×) |
| LanguageExt 4.4.9 `Fin<A>` | 34.0 ns, 0 B (3.7×) | 33.9 ns, 0 B (3.1×) |
| Funcky 4.1.0 `Result<T>` | 12.5 ns, 0 B (1.4×) | 16.5 ns, 0 B (1.5×) |
| Optional 4.0.0 `Option<T, TException>` | 22.4 ns, 72 B (2.5×) | 21.8 ns, 72 B (2.0×) |
| OneOf 3.0.271 | 11.6 ns, 0 B (1.3×) | 15.6 ns, 0 B (1.4×) |

### Returning a result from a method

A method that is not inlined creates a successful result and returns it, and the caller reads the value.
(Inlined, the compiler removes the result type of the struct libraries altogether.)

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 0.890 ns, 0 B | 1.66 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 1.15 ns, 0 B (1.3×) | 1.83 ns, 0 B (1.1×) |
| FluentResults 4.0.0 | 20.0 ns, 160 B (23×) | 21.1 ns, 160 B (13×) |
| ErrorOr 2.1.1 | 0.893 ns, 0 B (1.0×) | 1.58 ns, 0 B (1.0×) |
| Ardalis.Result 10.1.0 | 6.12 ns, 64 B (6.9×) | 6.94 ns, 72 B (4.2×) |
| LanguageExt 4.4.9 `Fin<A>` | 2.12 ns, 0 B (2.4×) | 2.89 ns, 0 B (1.7×) |
| Funcky 4.1.0 `Result<T>` | 2.61 ns, 0 B (2.9×) | 3.69 ns, 0 B (2.2×) |
| Optional 4.0.0 `Option<T, TException>` | 1.12 ns, 0 B (1.3×) | 2.78 ns, 0 B (1.7×) |
| OneOf 3.0.271 | 1.11 ns, 0 B (1.3×) | 1.85 ns, 0 B (1.1×) |

> **This library is level with the fastest here.** The struct libraries are within two nanoseconds of each other (Funcky, 2.6 and 3.7 ns, is the slowest).
> For the `int` ErrorOr (0.893 ns) and this library (0.890 ns) are level; for the `Customer` ErrorOr (1.58 ns) is 0.08 ns ahead of this library (1.66 ns),
> and CSharpFunctionalExtensions (1.83 ns) and OneOf (1.85 ns) are 0.2 ns behind.
> In the previous run (2026-11-20) ErrorOr, this library and OneOf were level at 1.97 to 1.99 ns for the `Customer`,
> and ErrorOr and this library at 0.99 ns for the `int`.
> A result stores a single `null` for success here, as ErrorOr does, and is 16 bytes for either payload,
> so we did not find a stable difference, and a difference of this size moves from run to run.

### Creating a failure

A method that is not inlined creates a failed result with a new error and returns it; the caller asks whether it failed.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 6.06 ns, 64 B | 6.43 ns, 64 B |
| CSharpFunctionalExtensions 3.7.0 | 0.812 ns, 0 B (0.1×) | 1.01 ns, 0 B (0.2×) |
| FluentResults 4.0.0 | 46.8 ns, 360 B (7.7×) | 46.6 ns, 360 B (7.3×) |
| ErrorOr 2.1.1 | 7.94 ns, 88 B (1.3×) | 6.96 ns, 88 B (1.1×) |
| Ardalis.Result 10.1.0 | 8.50 ns, 96 B (1.4×) | 8.09 ns, 104 B (1.3×) |
| LanguageExt 4.4.9 `Fin<A>` | 4.53 ns, 48 B (0.7×) | 5.05 ns, 48 B (0.8×) |
| Funcky 4.1.0 `Result<T>` | 16 μs, 17559 B (2701×) | 17 μs, 18026 B (2703×) |
| Optional 4.0.0 `Option<T, TException>` | 1.14 ns, 0 B (0.2×) | 0.532 ns, 0 B (0.08×) |
| OneOf 3.0.271 | 0.951 ns, 0 B (0.2×) | 1.25 ns, 0 B (0.2×) |
| Wyzely, a rich error (kind, detail, context frame) | 44.2 ns, 416 B (7.3×) | n/a |

> **Why this library is not the fastest here.** An error is an object here: a plain one is 64 B and takes about 6 ns to create,
> because it can carry a message template, a kind, a code and a cause, and, in a second object that only a rich error has, details, context and children.
> CSharpFunctionalExtensions, Optional and OneOf are faster because their error is a string literal or a struct, which costs nothing to create,
> and they cannot carry any of that.
> Among the libraries whose error is an object this library is now faster to create than ErrorOr (88 B, 7.0 to 7.9 ns)
> and Ardalis.Result (96 to 104 B, 8.1 to 8.5 ns)
> and allocates less than both; only LanguageExt (48 B, 4.5 to 5.1 ns) is smaller and faster.
> The price is paid by a rich error, which has a second object: 416 B and 44 ns for a kind, a detail and a context frame, against 368 B and 40 ns before.
> Every factory builds exactly one object (`ErrorAllocationTests`). An error that is created once and reused, as in the chains above, costs nothing.

### A completed `Task<Result<T>>` as the receiver

The receiver is a task that is already completed and every delegate is synchronous: what does the asynchronous machinery cost?

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 18.7 ns, 160 B | 20.8 ns, 160 B |
| CSharpFunctionalExtensions 3.7.0 | 43.9 ns, 240 B (2.4×) | 48.3 ns, 264 B (2.3×) |
| FluentResults 4.0.0 | 156 ns, 1160 B (8.3×) | 160 ns, 1160 B (7.7×) |
| ErrorOr 2.1.1 | 40.3 ns, 240 B (2.2×) | 44.4 ns, 240 B (2.1×) |
| Ardalis.Result 10.1.0 | 46.2 ns, 408 B (2.5×) | 51.9 ns, 432 B (2.5×) |
| LanguageExt 4.4.9 `Fin<A>` | 22.4 ns, 0 B (1.2×) | 24.0 ns, 0 B (1.2×) |
| Funcky 4.1.0 `Result<T>` | 43.9 ns, 240 B (2.3×) | 52.1 ns, 264 B (2.5×) |
| Optional 4.0.0 `Option<T, TException>` | 17.8 ns, 24 B (1.0×) | 17.5 ns, 24 B (0.8×) |
| OneOf 3.0.271 | 12.4 ns, 0 B (0.7×) | 13.3 ns, 0 B (0.6×) |
| Wyzely, awaiting first and then running the synchronous chain | 10.5 ns, 0 B (0.6×) | 11.8 ns, 0 B (0.6×) |

> **Why this library is not the fastest here.** A method that returns a `Task<Result<T>>` has to allocate a task for every step that changes the result,
> so a chain of two such steps is 160 B whatever the library does: nothing below that is possible with this return type.
> Optional and OneOf are level or faster, and LanguageExt allocates less, only because they have no such methods, so their users await first, and so can you:
> the last row is as fast as theirs or faster (10.5 ns against 12.4 ns for OneOf, 0 B).
> Among the libraries that do offer `Task` methods this one is the fastest (about twice as fast as CSharpFunctionalExtensions, ErrorOr and Funcky)
> and allocates the least; steps that leave the result as it was hand back the task they received.

### A completed `ValueTask<Result<T>>` as the receiver

The same with a `ValueTask`, which exists so that work that completes synchronously allocates nothing.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 10.7 ns, 0 B | 11.4 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 84.9 ns, 0 B (7.9×) | 86.2 ns, 0 B (7.6×) |
| FluentResults 4.0.0 | 146 ns, 1056 B (14×) | 153 ns, 1056 B (13×) |
| ErrorOr 2.1.1 | 14.2 ns, 0 B (1.3×) | 14.3 ns, 0 B (1.3×) |
| Ardalis.Result 10.1.0 | 31.8 ns, 256 B (3.0×) | 32.7 ns, 288 B (2.9×) |
| LanguageExt 4.4.9 `Fin<A>` | 23.7 ns, 0 B (2.2×) | 24.4 ns, 0 B (2.1×) |
| Funcky 4.1.0 `Result<T>` | 68.8 ns, 0 B (6.4×) | 89.4 ns, 0 B (7.8×) |
| Optional 4.0.0 `Option<T, TException>` | 18.1 ns, 24 B (1.7×) | 17.6 ns, 24 B (1.5×) |
| OneOf 3.0.271 | 15.0 ns, 0 B (1.4×) | 16.1 ns, 0 B (1.4×) |
| Wyzely, awaiting first and then running the synchronous chain | 11.3 ns, 0 B (1.1×) | 12.3 ns, 0 B (1.1×) |

### A synchronous result followed by an asynchronous step

The receiver is a plain result, the first step is an asynchronous delegate that returns an already completed task, and a `Map` follows.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 13.3 ns, 80 B | 12.5 ns, 80 B |
| CSharpFunctionalExtensions 3.7.0 | 23.2 ns, 80 B (1.7×) | 23.9 ns, 80 B (1.9×) |
| FluentResults 4.0.0 | 39.4 ns, 256 B (3.0×) | 42.3 ns, 256 B (3.4×) |
| ErrorOr 2.1.1 | 29.5 ns, 160 B (2.2×) | 29.8 ns, 160 B (2.4×) |
| Ardalis.Result 10.1.0 | 7.40 ns, 0 B (0.6×) | 7.91 ns, 0 B (0.6×) |
| LanguageExt 4.4.9 `Fin<A>` | 8.66 ns, 0 B (0.7×) | 8.73 ns, 0 B (0.7×) |
| Funcky 4.1.0 `Result<T>` | 11.1 ns, 0 B (0.8×) | 11.7 ns, 0 B (0.9×) |
| Optional 4.0.0 `Option<T, TException>` | 13.4 ns, 24 B (1.0×) | 11.8 ns, 24 B (0.9×) |
| OneOf 3.0.271 | 8.23 ns, 0 B (0.6×) | 8.13 ns, 0 B (0.7×) |
| Wyzely, awaiting first and then running the synchronous chain | 9.01 ns, 0 B (0.7×) | 8.99 ns, 0 B (0.7×) |

> **Why this library is not the fastest here.** The `Map` that follows the asynchronous step has to return a task with a new value, which is the 80 B.
> The libraries in the table that are faster are measured with hand-written code (check the result, await the step), which has no task to create;
> the last row is the same thing written with this library (9.0 ns, 0 B), which is within about 1.6 ns of the fastest of them (7.4 to 7.9 ns).
> Among the libraries that offer a `Bind` with an asynchronous delegate this one is the fastest.

### Code that can throw, turned into a result

`Result.Try` or its nearest equivalent, around a call that succeeds and around a call that throws (`int.Parse` for the `int`,
a lookup that throws for the `Customer`). A throw costs microseconds whatever the library, so the failure columns are dominated by the exception.

| Library | `int`, call succeeds | `int`, call throws | `Customer`, call succeeds | `Customer`, call throws |
|---|---|---|---|---|
| **Wyzely.Functional.Result** | 6.64 ns, 0 B | 1.6 μs, 528 B | 2.02 ns, 0 B | 1.6 μs, 520 B |
| CSharpFunctionalExtensions 3.7.0 | 11.7 ns, 0 B (1.8×) | 1.5 μs, 464 B (0.9×) | 10.7 ns, 0 B (5.3×) | 1.6 μs, 456 B (1.0×) |
| FluentResults 4.0.0 | 34.2 ns, 208 B (5.2×) | 1.9 μs, 1080 B (1.2×) | 31.3 ns, 208 B (15×) | 1.7 μs, 1072 B (1.1×) |
| ErrorOr 2.1.1 | 7.59 ns, 0 B (1.1×) | 1.5 μs, 552 B (0.9×) | 4.79 ns, 0 B (2.4×) | 1.5 μs, 544 B (0.9×) |
| Ardalis.Result 10.1.0 | 11.7 ns, 64 B (1.8×) | 1.5 μs, 560 B (0.9×) | 7.73 ns, 72 B (3.8×) | 1.4 μs, 560 B (0.9×) |
| LanguageExt 4.4.9 `Fin<A>` | 26.8 ns, 200 B (4.0×) | 1.6 μs, 664 B (1.0×) | 28.9 ns, 208 B (14×) | 1.4 μs, 536 B (0.9×) |
| Funcky 4.1.0 `Result<T>` | 8.98 ns, 0 B (1.4×) | 5.5 μs, 3449 B (3.4×) | 4.10 ns, 0 B (2.0×) | 5.0 μs, 3896 B (3.2×) |
| Optional 4.0.0 `Option<T, TException>` | 7.75 ns, 0 B (1.2×) | 1.5 μs, 464 B (0.9×) | 4.39 ns, 0 B (2.2×) | 1.3 μs, 328 B (0.8×) |
| OneOf 3.0.271 | 8.28 ns, 0 B (1.2×) | 1.5 μs, 464 B (0.9×) | 3.76 ns, 0 B (1.9×) | 1.4 μs, 456 B (0.9×) |

> **Why this library is not the fastest on the failure columns.**
> A throw costs about 2 μs whatever the library does, and the columns differ by less than the run-to-run noise of an exception
> (1.3 to 1.9 μs in this run, 1.2 to 1.6 μs in the first run of the day, 1.4 to 2.0 μs on 2026-11-20).
> This library allocates 64 B more than a hand-written `try`/`catch` that returns a string or a struct, and that is the `Error` object.
> On the success columns it is the fastest. Funcky is about three times slower on the failure path (about 5 μs).

### Conditional steps

`MapIf`, `BindIf` and `EnsureNot`, then `Match`: a step that runs only when a condition holds.
A library without conditional methods has the condition written inside the step, as a conditional expression (and a failing check as a `Bind`);
CSharpFunctionalExtensions has `MapIf`, `BindIf` and `EnsureNot` of its own. Every library computes the same value.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Result** | 1.66 ns, 0 B | 3.34 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 17.5 ns, 24 B (11×) | 25.6 ns, 24 B (7.7×) |
| FluentResults 4.0.0 | 140 ns, 1104 B (84×) | 150 ns, 1104 B (45×) |
| ErrorOr 2.1.1 | 2.60 ns, 0 B (1.6×) | 3.60 ns, 0 B (1.1×) |
| Ardalis.Result 10.1.0 | 17.2 ns, 192 B (10×) | 24.3 ns, 288 B (7.3×) |
| LanguageExt 4.4.9 `Fin<A>` | 14.3 ns, 0 B (8.6×) | 16.8 ns, 0 B (5.0×) |
| Funcky 4.1.0 `Result<T>` | 4.40 ns, 0 B (2.7×) | 6.33 ns, 0 B (1.9×) |
| Optional 4.0.0 `Option<T, TException>` | 6.74 ns, 24 B (4.1×) | 9.23 ns, 24 B (2.8×) |
| OneOf 3.0.271 | 3.67 ns, 0 B (2.2×) | 5.45 ns, 0 B (1.6×) |
| Wyzely, written with `Map`, `Bind` and `Ensure` instead of the conditional methods | 1.55 ns, 0 B (0.9×) | 2.61 ns, 0 B (0.8×) |

> **What this shows.** The conditional methods cost what the steps they replace cost: the last row, the same chain written with `Map`,
> `Bind` and `Ensure`, took 1.55 ns for the `int` against 1.66 ns, and 2.61 ns against 3.34 ns for the `Customer`: less than a nanosecond apart.
> At these sizes the JIT inlines the whole chain, and a difference of a nanosecond says nothing about the libraries.
> ErrorOr (2.60 and 3.60 ns), OneOf (3.67 and 5.45 ns) and Funcky (4.40 and 6.33 ns) are in the same range,
> and ErrorOr was level with this library for the `Customer`.
> CSharpFunctionalExtensions offers the same three methods, took 8 to 11 times as long and allocated 24 B;
> we did not investigate where the allocation comes from.

### Combining results

Eight results combined into one result that holds the list of the values; in the failing columns the fifth of them has failed.
CSharpFunctionalExtensions (`Combine`), FluentResults (`Merge`), Funcky (`Sequence`) and LanguageExt (`Sequence`) offer the operation.
ErrorOr, Ardalis.Result, Optional and OneOf do not, so a loop that a user would write is measured for them. Every library computes the same value.

| Library | `int`, all succeed | `int`, one fails | `string`, all succeed | `string`, one fails |
|---|---|---|---|---|
| **Wyzely.Functional.Result** | 16.5 ns, 88 B | 17.2 ns, 88 B | 25.3 ns, 120 B | 23.8 ns, 120 B |
| CSharpFunctionalExtensions 3.7.0 | 166 ns, 448 B (10×) | 228 ns, 816 B (13×) | 151 ns, 528 B (6.0×) | 216 ns, 888 B (9.1×) |
| FluentResults 4.0.0 | 242 ns, 1104 B (15×) | 236 ns, 640 B (14×) | 237 ns, 1136 B (9.4×) | 173 ns, 640 B (7.3×) |
| ErrorOr 2.1.1 | 17.3 ns, 88 B (1.1×) | 9.49 ns, 88 B (0.6×) | 24.3 ns, 120 B (1.0×) | 14.4 ns, 120 B (0.6×) |
| Ardalis.Result 10.1.0 | 22.1 ns, 88 B (1.3×) | 10.3 ns, 88 B (0.6×) | 26.1 ns, 120 B (1.0×) | 16.8 ns, 120 B (0.7×) |
| LanguageExt 4.4.9 `Fin<A>` | 44.0 ns, 128 B (2.7×) | 19.4 ns, 72 B (1.1×) | 55.9 ns, 176 B (2.2×) | 26.8 ns, 88 B (1.1×) |
| Funcky 4.1.0 `Result<T>` | 98.5 ns, 168 B (6.0×) | 65.7 ns, 88 B (3.8×) | 122 ns, 232 B (4.8×) | 69.3 ns, 120 B (2.9×) |
| Optional 4.0.0 `Option<T, TException>` | 17.3 ns, 88 B (1.1×) | 10.1 ns, 88 B (0.6×) | 29.4 ns, 120 B (1.2×) | 12.6 ns, 120 B (0.5×) |
| OneOf 3.0.271 | 17.4 ns, 88 B (1.1×) | 9.98 ns, 88 B (0.6×) | 21.7 ns, 120 B (0.9×) | 12.7 ns, 120 B (0.5×) |

> **Level with the hand-written loops when everything succeeds, and 7 to 11 ns behind when one result fails.**
> A loop stops at the first failure and keeps one error (ErrorOr, Ardalis.Result, Optional and OneOf: 9.5 to 29 ns, 88 to 120 B),
> while `Combine` in this library reads every result, so that it can aggregate the errors of all the failures and a consumer sees them at once.
> It gives the list of values its capacity up front and returns a single failure as it is, so it allocates what the loops allocate (88 and 120 B).
> All succeeding it took 16.5 and 25 ns against 17 to 22 and 22 to 29 ns for the loops; with one failure 17 and 24 ns against 9.5 to 10 and 12.6 to 17 ns.
> Among the libraries that offer the operation this one is the fastest and allocates the least
> (LanguageExt 44 and 56 ns, 128 and 176 B on success; Funcky 99 and 122 ns, 168 and 232 B).
> Before the change, in the first run of the day, it took 25 and 33 ns and 128 and 176 B on success, and 69 and 76 ns and 432 and 480 B with one failure.

### What the numbers say

- **Synchronous chains: this library is the fastest, with ErrorOr, CSharpFunctionalExtensions, OneOf and Funcky close behind, and none of them allocates.**
  The four-step chain took 4.6 ns here and 5.3 to 6.0 ns in those four for an `int` (5.2 ns against 6.1 to 9.1 ns for a `Customer`);
  differences of this size can change order from run to run.
  The others cost more: Optional 1.7 to 1.9 times (and 24 B), LanguageExt 3.2 to 3.3 times, Ardalis.Result 4.7 to 4.8 times (it is a class)
  and FluentResults 29 to 31 times (1,104 B). The eight-step chain shows the same picture.
- **The failure path is cheap here because the error already exists.** With a ready-made error this library took about 4 ns and allocated nothing.
  OneOf took 6.5 ns and Funcky 7.1 to 8.2 ns (both also without allocating), CSharpFunctionalExtensions and Optional two to three times as long,
  and ErrorOr 17 to 18 ns and 88 B (its list of errors), Ardalis.Result 320 to 352 B, FluentResults 1,200 B.
- **Creating an error is a cost of its own, and this library is not the cheapest at it** (see the note under the table).
  A plain `Error` is one object, 64 B and about 6 ns (it was 96 B and about 10 ns), and a rich one with a detail and a context frame
  is 416 B and about 44 ns (it was 368 B and about 40 ns).
  Funcky's `Result<T>.Error(exception)` took about 16 μs and 17 to 18 KB: its source records the stack trace of an exception that has none
  (see the [comparison](comparison.md)), which is a cost per new exception; a reused exception pays once.
- **Returning a result from a method costs 1 to 4 ns for every struct library, and the differences are a few tenths of a nanosecond.**
  FluentResults and Ardalis.Result allocate (160 B and 64 to 72 B) and take 6 to 21 ns.
- **Chaining on a completed `Task` allocates, for every library that offers it, and awaiting first is cheaper.**
  A step that changes the result creates a new task, and the chain here (`Map`, `Ensure`, `Bind`) took 160 B and 19 to 21 ns:
  the `Ensure` step hands back the task it received when the result is left as it was, as do `Tap`, `TapError`, `MapError` and `OrElse`,
  which saved 80 B and about a quarter of the time per such step. The other libraries with `Task` methods took 240 to 264 B (CSharpFunctionalExtensions,
  ErrorOr, Funcky), 408 to 432 B (Ardalis.Result) and 1,160 B (FluentResults), and two to eight times as long.
  Awaiting the task first and then running the synchronous chain allocated nothing and took about 11 ns, about twice as fast (see the extra row).
  **If you can await, await, and chain on the result.**
  The `Task` extension methods are for when you want the chain to read as one expression, or when the result has to stay in a task.
- **`ValueTask`: this library is the cheapest of the three that offer extension methods for it.** With a completed `ValueTask`,
  this library allocated nothing and took 11 ns. CSharpFunctionalExtensions took 85 to 86 ns and Funcky (since 4.1.0) 69 to 89 ns,
  six to eight times as long, also without allocating. For the libraries without them, await first and a synchronous chain took 14 to 24 ns,
  and FluentResults and Ardalis.Result allocated (1,056 B and 256 to 288 B).
- **A synchronous result followed by an asynchronous step** allocated 80 B in this library and CSharpFunctionalExtensions (the task of the `Map`),
  and nothing when the code checks the result and awaits by hand; the by-hand version took 28 to 32 % less time in this library's case.
- **`Try` on the success path** took 2 to 7 ns and allocated nothing in this library, and 4 to 9 ns in Funcky (`Result.Try`),
  Optional, OneOf and ErrorOr (hand-written `try`/`catch` for the last three, so the cost is the `try` region).
  CSharpFunctionalExtensions took 11 to 12 ns, and FluentResults and LanguageExt 27 to 34 ns and about 200 B.
  **On the failure path every library took 1.3 to 1.9 μs, which is the cost of the exception**, except Funcky at about 5 μs and 3.4 to 3.9 KB.
- **Conditional steps cost what the steps they replace cost.**
  `MapIf`, `BindIf` and `EnsureNot` took 1.7 ns (`int`) and 3.3 ns (`Customer`) in a four-step chain, close to the version written with `Map`,
  `Bind` and `Ensure`. Use them for the readability.
- **`Combine` is the fastest of the libraries that offer it, level with a hand-written loop when everything succeeds and 7 to 11 ns behind when one fails.**
  A loop stops at the first failure and this one collects every error.
  All succeeding it took 16 to 25 ns and 88 to 120 B for eight results; with one failure 17 to 24 ns and the same bytes, against 9.5 to 17 ns for the loops.
- **Value type and reference type behave alike.** The struct libraries allocate nothing in either; the class-based libraries allocate in both.
  Where a reference payload costs more, it is the larger struct (24 B instead of 16 B in most libraries), not an allocation.

### Caveats

- **One machine, one configuration.** The numbers are from one Windows machine and .NET 10.
  The previous full run (2026-11-20, .NET 10.0.15) differs from this one by a median of 16 % per table cell (217 compared, every cell with a time
  except Funcky, which changed version), with the worst at 47 % and 33 of the 201 cells of 2 ns or more above 25 %; the library code changed between them.
  A repeat on the same day, with the same code and only the Funcky package changed, differed by a median of 4 % (217 cells; the worst was
  ErrorOr in the four-step `int` chain, 9.42 and 5.34 ns), and a second full run later that day, after the library changes, differed from the first
  by a median of 8 % for the cells of the other libraries, which the changes did not touch.
  The noise within a day is therefore much smaller than the difference between days, but not zero.
  The ratios of sub-10 ns benchmarks are the least stable. Creating a plain `Error` took 15.4 ns in the previous run and 9.66 ns in this one,
  so even a number that is the baseline of its table is not a constant (the four-step `int` chain of this library took 5.03 ns and 4.60 ns).
  The runtime's tiered profile-guided optimization changes how well it inlines delegate calls,
  and earlier runs of this suite with other settings ranked the synchronous chains differently. Do not read a rank from a 10 % difference.
- **The scenarios are small on purpose.** They isolate the result type, with `static` lambdas and no I/O.
  Real code spends its time elsewhere, and only in loops over millions of results does the difference between 5 ns and 30 ns matter.
  FluentResults at 200 ns per chain is more than enough for most applications.
- **Equivalents are our choice**, as described above, and a library may have a faster way to do the same that we did not find.
- **No other runtime or platform.** Not Native AOT, not Linux or arm64. LanguageExt 5 (beta) is not included.
- **Delegates that capture variables allocate a closure** like in any C# code; use `static` lambdas on hot paths, as these benchmarks do.

Run them yourself (the whole suite takes about fifteen minutes; results differ by machine and runtime):

```shell
dotnet run -c Release --project benchmarks/Result.Benchmarks -- --filter "*"
dotnet run -c Release --project benchmarks/Result.Benchmarks -- --filter "*SyncSuccess*"
```
