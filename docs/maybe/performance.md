# Performance

[Back to the Maybe overview](../../src/Maybe/README.md)

These facts are checked by tests (`PerformanceTests` in `test/Maybe.Tests`), not just stated:

- `Maybe<int>` is **8 bytes**: the `int` and the flag.
- `Maybe<string>` is **two references wide**: the reference and the flag, padded to the size of a reference.
- A **synchronous chain that succeeds allocates 0 bytes**. The tested chain is `Some`, `Map`, `Filter`, `Bind` and `Match`, with `static` lambdas,
  measured with `GC.GetAllocatedBytesForCurrentThread` over 1000 iterations after a warm-up.
- A **synchronous chain that ends in none allocates 0 bytes** either. The tested chain is `Some`, `Filter` (which turns it into none),
  `Map` and `ValueOr`.

- A **`Task` chain over a reference type that stays none allocates 0 bytes.** Two tests cover it: `Map`, `Filter` and `Bind` on an already completed
  `Task<Maybe<string>>` that holds none, and `Bind` of a synchronous none with a `Task` delegate. The generated fast paths return one cached
  completed task per type for none (`MaybeTasks<T>.None`, internal). Before the cache, `Task.FromResult(default)` of a `Maybe<string>` allocated
  80 bytes (measured with `GC.GetAllocatedBytesForCurrentThread`); for `Maybe<int>` the runtime already caches it, so there was never anything to fix.

- On an already completed `Task`, a step that leaves the maybe as it was hands back the task it received and allocates nothing: `Filter` that
  keeps the value or meets none, `Tap`, `TapNone` and `OrElse` (`CompletedTaskReuseTests`). `Map` and `Bind` never do, because they can change the value.

Limits of what is claimed:

- The tests run on `net10.0` and `net11.0`.
- The size claims are for the layout on a 64-bit runtime as the tests ran it; the test for a reference compares with `2 * nint.Size`.
- Delegates that capture variables allocate a closure like in any C# code; use `static` lambdas on hot paths, as the tested chains do.
- Asynchronous chains allocate what `Task` and `ValueTask` allocate. **We make no allocation claim for them**, apart from the none case above,
  and none for the `Task`/`ValueTask` fast paths beyond what the code does (an already completed receiver is read without a state machine).
- The none cache is covered for the two cases named above only; the other generated variants use it but have no test of their own.
- **Timings are measurements, not guarantees.**
  They are in the [benchmarks](#benchmarks-against-the-other-libraries) below, with their caveats; only the size and allocation claims above are tests.

## Benchmarks against the other libraries

`benchmarks/Maybe.Benchmarks` runs the same scenarios against five other libraries, with this library as the baseline in every table:
CSharpFunctionalExtensions 3.7.0 (`Maybe<T>`), LanguageExt 4.4.9 (`Option<A>`), Funcky 4.1.0 (`Option<T>`),
Optional 4.0.0 (`Option<T>`) and OneOf 3.0.271 (a union, written as `OneOf<T, None>`). The libraries are described in the [comparison](comparison.md).
**Treat the numbers as indicative, not as a verdict.** The caveats are at the end of this section.

Every scenario exists twice: with a **value type** (`int`) and with a **reference type** (a `Customer` class, from which the chain takes the name, a `string`,
and carries it on). The chains never allocate a new payload, so the allocation columns show what the maybe type costs and not what the payload costs.

**How to read a cell:** `5.71 ns, 0 B (1.3×)` is the mean time per operation, the bytes allocated per operation,
and the time relative to this library (smaller than `1.0×` means faster than this library). The ratio is left out when this library's own time is below 0.5 ns.
The setup: BenchmarkDotNet 0.15.8, .NET 10.0.15, an Intel Core Ultra 7 265H, Windows 11, the in-process toolchain,
5 warm-up and 10 measured iterations of 100 ms per benchmark, one full run on 2026-12-21.

**What "nearest equivalent" means.** The chains are written the way a user of each library would write them:

- `Filter` is `Where` in CSharpFunctionalExtensions, Funcky and the LINQ-style names, `Bind` is `SelectMany` or `FlatMap`,
  and Funcky puts the none branch first in `Match`. OneOf has only `MapT0` and `Match`, so its chains are written with `Match`.
- A library without extension methods for `Task<Maybe<T>>` or `ValueTask<Maybe<T>>` is measured the way its user must write it: **await first,
  then run the synchronous chain** (LanguageExt, whose asynchronous work goes through a separate `OptionAsync<A>` type that is not measured here,
  Optional and OneOf). Funcky has `Select` and `SelectMany` for both since 4.1.0, and no `Where`, so its filter is a `SelectMany` step.
  The same style is shown for this library as an extra row, so the two ways can be compared.
  In the scenario with an asynchronous step after a synchronous maybe, every library except this one and CSharpFunctionalExtensions is measured that way.
- Delegates are `static` lambdas.

The code is in the repository. If you think a chain is written unfairly for a library, say so: it is a judgment, not a measurement.

### Synchronous chain, every step keeps its value

Four steps: `Map`, `Filter`, `Bind`, `Match`.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 3.99 ns, 0 B | 5.22 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 5.24 ns, 0 B (1.3×) | 10.4 ns, 0 B (2.0×) |
| LanguageExt 4.4.9 `Option<A>` | 4.80 ns, 0 B (1.2×) | 10.0 ns, 0 B (1.9×) |
| Funcky 4.1.0 `Option<T>` | 4.01 ns, 0 B (1.0×) | 10.0 ns, 0 B (1.9×) |
| Optional 4.0.0 `Option<T>` | 16.5 ns, 24 B (4.1×) | 8.58 ns, 24 B (1.6×) |
| OneOf 3.0.271 `OneOf<T, None>` | 5.00 ns, 0 B (1.3×) | 6.38 ns, 0 B (1.2×) |

### Synchronous chain, the filter rejects the value

The same chain, but the filter rejects the value, so the later steps are skipped and the none branch of `Match` runs.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 3.67 ns, 0 B | 4.05 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 4.16 ns, 0 B (1.1×) | 4.29 ns, 0 B (1.1×) |
| LanguageExt 4.4.9 `Option<A>` | 4.07 ns, 0 B (1.1×) | 4.20 ns, 0 B (1.0×) |
| Funcky 4.1.0 `Option<T>` | 3.75 ns, 0 B (1.0×) | 3.79 ns, 0 B (0.9×) |
| Optional 4.0.0 `Option<T>` | 11.0 ns, 24 B (3.0×) | 8.85 ns, 24 B (2.2×) |
| OneOf 3.0.271 `OneOf<T, None>` | 4.70 ns, 0 B (1.3×) | 5.89 ns, 0 B (1.5×) |

### Synchronous chain of eight steps

`Map`, `Filter`, `Bind`, `Map`, `Filter`, `Bind`, `Map`, `Match`.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 5.61 ns, 0 B | 7.73 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 6.87 ns, 0 B (1.2×) | 20.3 ns, 0 B (2.6×) |
| LanguageExt 4.4.9 `Option<A>` | 6.62 ns, 0 B (1.2×) | 17.4 ns, 0 B (2.2×) |
| Funcky 4.1.0 `Option<T>` | 5.97 ns, 0 B (1.1×) | 17.0 ns, 0 B (2.2×) |
| Optional 4.0.0 `Option<T>` | 40.0 ns, 72 B (7.1×) | 19.9 ns, 72 B (2.6×) |
| OneOf 3.0.271 `OneOf<T, None>` | 25.1 ns, 0 B (4.5×) | 32.8 ns, 0 B (4.2×) |

### Returning a maybe from a method

A method that is not inlined creates a maybe that holds a value and returns it, and the caller reads the value.
(Inlined, the compiler removes the maybe type of the struct libraries altogether.)

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 0.897 ns, 0 B | 1.59 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 0.899 ns, 0 B (1.0×) | 1.98 ns, 0 B (1.2×) |
| LanguageExt 4.4.9 `Option<A>` | 1.17 ns, 0 B (1.3×) | 1.65 ns, 0 B (1.0×) |
| Funcky 4.1.0 `Option<T>` | 1.12 ns, 0 B (1.2×) | 1.64 ns, 0 B (1.0×) |
| Optional 4.0.0 `Option<T>` | 0.846 ns, 0 B (0.9×) | 1.67 ns, 0 B (1.1×) |
| OneOf 3.0.271 `OneOf<T, None>` | 0.915 ns, 0 B (1.0×) | 1.61 ns, 0 B (1.0×) |

> **Why this library is not the fastest for the `int`, and is not clearly ahead for the `Customer`.**
> For the `int` Optional (0.846 ns) is 0.05 ns ahead of this library (0.897 ns),
> and CSharpFunctionalExtensions (0.899 ns) and OneOf (0.915 ns) are level with it:
> within noise. For the `Customer` this library is the first (1.59 ns), but OneOf (1.61 ns), Funcky (1.64 ns), LanguageExt (1.65 ns) and Optional (1.67 ns)
> are within 0.1 ns of it, which is also noise; CSharpFunctionalExtensions (1.98 ns) is behind. A tenth of a nanosecond moves from run to run:
> in a repeat run on the same day this library took 1.71 ns for the `Customer` and was behind four of them.

### From a value that may be missing

An `int?` or a `string` that may be `null` becomes a maybe, which is then read. OneOf has no counterpart.

| Library | `int?` with a value | `int?` that is null | `string` with a value | `string` that is null |
|---|---|---|---|---|
| **Wyzely.Functional.Maybe** | 1.13 ns, 0 B | 0.548 ns, 0 B | 1.19 ns, 0 B | 0.513 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 2.06 ns, 0 B (1.8×) | 0.278 ns, 0 B (0.5×) | 2.21 ns, 0 B (1.9×) | 0.573 ns, 0 B (1.1×) |
| LanguageExt 4.4.9 `Option<A>` | 2.44 ns, 0 B (2.2×) | 1.58 ns, 0 B (2.9×) | 2.02 ns, 0 B (1.7×) | 1.58 ns, 0 B (3.1×) |
| Funcky 4.1.0 `Option<T>` | 2.96 ns, 0 B (2.6×) | 1.59 ns, 0 B (2.9×) | 2.03 ns, 0 B (1.7×) | 1.00 ns, 0 B (2.0×) |
| Optional 4.0.0 `Option<T>` | 2.47 ns, 0 B (2.2×) | 0.510 ns, 0 B (0.9×) | 2.14 ns, 0 B (1.8×) | 0.769 ns, 0 B (1.5×) |

> **Why this library is not the fastest in every column.**
> Where a value is missing the work is a single test, and the times are 0.3 to 0.8 ns for this library, CSharpFunctionalExtensions and Optional:
> that is the loop of the benchmark itself, and a difference of a few tenths of a nanosecond there says nothing
> (the `int?` that is null took 0.518 ns here in the run of 2026-11-20, 0.548 ns in this one and 0.344 ns in a repeat on the same day).
> With a value this library is the fastest.

### A completed `Task<Maybe<T>>` as the receiver

The receiver is a task that is already completed and every delegate is synchronous.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 31.1 ns, 144 B | 19.4 ns, 160 B |
| CSharpFunctionalExtensions 3.7.0 | 43.9 ns, 216 B (1.4×) | 38.3 ns, 240 B (2.0×) |
| LanguageExt 4.4.9 `Option<A>` | 11.1 ns, 0 B (0.4×) | 16.6 ns, 0 B (0.9×) |
| Funcky 4.1.0 `Option<T>` | 49.1 ns, 216 B (1.6×) | 42.5 ns, 240 B (2.2×) |
| Optional 4.0.0 `Option<T>` | 24.2 ns, 24 B (0.8×) | 16.3 ns, 24 B (0.8×) |
| OneOf 3.0.271 `OneOf<T, None>` | 11.5 ns, 0 B (0.4×) | 14.9 ns, 0 B (0.8×) |
| Wyzely, awaiting first and then running the synchronous chain | 10.8 ns, 0 B (0.3×) | 10.8 ns, 0 B (0.6×) |

> **Why this library is not the fastest here.** A method that returns a `Task<Maybe<T>>` has to allocate a task for every step that changes the maybe,
> so a chain of two such steps is 144 to 160 B whatever the library does.
> LanguageExt, Optional and OneOf are faster or allocate less only because they have no such methods, so their users await first, and so can you:
> the last row is as fast as theirs or faster (11 ns, 0 B, against 11 to 17 ns for LanguageExt and OneOf).
> Among the libraries that offer `Task` methods (CSharpFunctionalExtensions and, since 4.1.0, Funcky) this one is the fastest and allocates the least.
> The `int` chain is slower than the `Customer` chain (31 against 19 ns) in every run, with fewer bytes allocated; a single step costs about the same for both,
> and we did not find the cause.

### A completed `ValueTask<Maybe<T>>` as the receiver

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 17.6 ns, 0 B | 14.4 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 56.4 ns, 0 B (3.2×) | 80.7 ns, 0 B (5.6×) |
| LanguageExt 4.4.9 `Option<A>` | 15.6 ns, 0 B (0.9×) | 23.6 ns, 0 B (1.6×) |
| Funcky 4.1.0 `Option<T>` | 57.5 ns, 0 B (3.3×) | 67.8 ns, 0 B (4.7×) |
| Optional 4.0.0 `Option<T>` | 28.6 ns, 24 B (1.6×) | 21.5 ns, 24 B (1.5×) |
| OneOf 3.0.271 `OneOf<T, None>` | 15.6 ns, 0 B (0.9×) | 15.1 ns, 0 B (1.0×) |
| Wyzely, awaiting first and then running the synchronous chain | 14.6 ns, 0 B (0.8×) | 16.1 ns, 0 B (1.1×) |

> **Why this library is not the fastest here.** For the `int` OneOf and LanguageExt (15.6 ns), which await first, are 2 ns ahead of this library (17.6 ns);
> for the `Customer` this library (14.4 ns) is ahead of OneOf (15.1 ns).
> Most of each number is the `await` of the benchmark method itself (about 10 ns),
> and every step of a chain on a `ValueTask` costs about 2 ns more than the same step on a plain maybe,
> as a `ValueTask<Maybe<int>>` is a 24-byte struct that is passed along and created again by every step.
> Awaiting first and using the synchronous chain is the way to avoid that: the last row is as fast as the fastest for the `int` (14.6 against 15.6 ns),
> and 1.7 ns behind this library's own `ValueTask` methods for the `Customer` (16.1 against 14.4 ns).
> Among the libraries that offer `ValueTask` methods (CSharpFunctionalExtensions and, since 4.1.0, Funcky) this one is the fastest.

### A synchronous maybe followed by an asynchronous step

The receiver is a plain maybe, the first step is an asynchronous delegate that returns an already completed task, and a `Map` follows.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 16.9 ns, 72 B | 15.5 ns, 72 B |
| CSharpFunctionalExtensions 3.7.0 | 19.8 ns, 72 B (1.2×) | 19.1 ns, 72 B (1.2×) |
| LanguageExt 4.4.9 `Option<A>` | 8.84 ns, 0 B (0.5×) | 8.71 ns, 0 B (0.6×) |
| Funcky 4.1.0 `Option<T>` | 9.64 ns, 0 B (0.6×) | 9.13 ns, 0 B (0.6×) |
| Optional 4.0.0 `Option<T>` | 12.0 ns, 24 B (0.7×) | 11.0 ns, 24 B (0.7×) |
| OneOf 3.0.271 `OneOf<T, None>` | 8.01 ns, 0 B (0.5×) | 8.26 ns, 0 B (0.5×) |
| Wyzely, awaiting first and then running the synchronous chain | 8.49 ns, 0 B (0.5×) | 8.73 ns, 0 B (0.6×) |

> **Why this library is not the fastest here.** The `Map` that follows the asynchronous step has to return a task with a new value, which is the 72 B.
> The libraries in the table that are faster are measured with hand-written code (check the maybe, await the step), which has no task to create;
> the last row is the same thing written with this library (8.5 and 8.7 ns, 0 B): 0.5 ns behind the fastest of them (OneOf, 8.0 and 8.3 ns).
> Among the libraries that offer a `Bind` with an asynchronous delegate this one is the fastest.

### Asking whether the value satisfies a condition

`Any` or its nearest equivalent on a maybe that is asked once. LanguageExt and Optional have `Exists`.
CSharpFunctionalExtensions and Funcky have no such method: `Where` followed by `HasValue` or `Match` is measured. OneOf has only `Match`.
Every library gives the same answer.

| Library | `int`, has a value | `int`, none | `string`, has a value | `string`, none |
|---|---|---|---|---|
| **Wyzely.Functional.Maybe** | 0.488 ns, 0 B | 0.0338 ns, 0 B | 0.464 ns, 0 B | 0.0482 ns, 0 B |
| CSharpFunctionalExtensions 3.7.0 | 1.65 ns, 0 B | 0.277 ns, 0 B | 1.61 ns, 0 B | 0.295 ns, 0 B |
| LanguageExt 4.4.9 `Option<A>` | 0.723 ns, 0 B | 0.0793 ns, 0 B | 0.744 ns, 0 B | 0.0547 ns, 0 B |
| Funcky 4.1.0 `Option<T>` | 2.03 ns, 0 B | 0.366 ns, 0 B | 2.27 ns, 0 B | 0.414 ns, 0 B |
| Optional 4.0.0 `Option<T>` | 0.708 ns, 0 B | 0.231 ns, 0 B | 0.715 ns, 0 B | 0.440 ns, 0 B |
| OneOf 3.0.271 `OneOf<T, None>` | 0.543 ns, 0 B | 0.0864 ns, 0 B | 0.512 ns, 0 B | 0.0681 ns, 0 B |

> **Do not read a rank from this table.** Every cell is 2.3 ns or less, and more than half of them (14 of 24) are below 0.5 ns,
> which is the loop of the benchmark itself:
> the JIT inlines the whole call and the none columns come close to the useful resolution of the timer. What can be read is that nothing allocates,
> and that the libraries that need two steps for the question (CSharpFunctionalExtensions, Funcky) took 1.6 to 2.3 ns where one step took 0.5 to 0.7 ns.

### Collecting the values of a sequence of maybes

Eight maybes, every second one is none; the values are collected and added up. CSharpFunctionalExtensions has `Choose`, LanguageExt `Somes`, Optional `Values`.
Funcky has none, so every option is turned into a sequence of one and joined with `SelectMany`; OneOf collects with a loop. Every library computes the same sum.

| Library | Value type (`int`) | Reference type (`Customer`) |
|---|---|---|
| **Wyzely.Functional.Maybe** | 27.0 ns, 88 B | 37.7 ns, 88 B |
| CSharpFunctionalExtensions 3.7.0 | 25.2 ns, 88 B (0.9×) | 30.5 ns, 88 B (0.8×) |
| LanguageExt 4.4.9 `Option<A>` | 27.3 ns, 88 B (1.0×) | 36.8 ns, 88 B (1.0×) |
| Funcky 4.1.0 `Option<T>` | 40.2 ns, 104 B (1.5×) | 54.5 ns, 104 B (1.4×) |
| Optional 4.0.0 `Option<T>` | 27.0 ns, 88 B (1.0×) | 38.3 ns, 88 B (1.0×) |
| OneOf 3.0.271 `OneOf<T, None>` | 29.2 ns, 128 B (1.1×) | 37.6 ns, 160 B (1.0×) |

> **No meaningful difference, except Funcky.**
> The libraries are within 25 to 39 ns of each other, and the 88 B are the list or sequence that holds the four values (OneOf allocates 128 and 160 B).
> Funcky's `WhereSelect` is about 1.5 times slower (40 and 55 ns) and allocates 104 B.
> For the `int` CSharpFunctionalExtensions (25.2 ns) is 1.8 ns ahead of this library (27.0 ns),
> and LanguageExt (27.3 ns) and Optional (27.0 ns) are level with it.
> For the `Customer` CSharpFunctionalExtensions (30.5 ns) is ahead of this library (37.7 ns), and LanguageExt (36.8 ns), OneOf (37.6 ns)
> and Optional (38.3 ns) are not; we did not investigate the gap, and the caveats below say how much runs differ.

### What the numbers say

- **On synchronous chains this library is level with the fastest for an `int` and ahead for a reference type.**
  The four-step chain took 4.0 ns here and 4.0 to 5.2 ns in Funcky (level, at 4.0 ns), LanguageExt, OneOf and CSharpFunctionalExtensions,
  without allocating; the differences are inside the run-to-run noise.
  With a reference type CSharpFunctionalExtensions, LanguageExt and Funcky took about 1.9 to 2.0 times as long (10.0 to 10.4 ns) and OneOf 1.2 times.
  Optional allocated 24 B per chain and took 1.6 to 4.1 times as long (8.6 to 16.5 ns).
  The eight-step chain shows the same picture, except that OneOf (25 and 33 ns) and Optional (40 and 20 ns, 72 B) fall further behind.
- **When the filter rejects, this library, CSharpFunctionalExtensions, LanguageExt and Funcky are close** at 3.7 to 4.3 ns, OneOf took 4.7 to 5.9 ns,
  and Optional 8.9 to 11 ns with 24 B.
- **Making a maybe from a nullable** is 1.1 ns (an `int?`) and 1.2 ns (a `string`) for this library with a value, and the others took 2.0 to 3.0 ns.
  With nothing in it every library was between 0.3 and 1.6 ns, which is the loop of the benchmark.
- **Chaining on a completed `Task` allocates, and awaiting first is cheaper.** A `Task<Maybe<T>>` chain in this library allocated 144 to 160 B and took
  19 to 31 ns; the `Filter` step hands back the task it received when the maybe is left as it was, as do `Tap`, `TapNone` and `OrElse`.
  Awaiting the task and then running the synchronous chain allocated nothing and took about 11 ns.
  The same holds for the other libraries: their await-first chains took 11 to 24 ns.
  **If you can await, await, and chain on the result.** The `Task` extension methods are for when you want the chain to read as one expression, or when the
  maybe has to stay in a task. CSharpFunctionalExtensions and Funcky (since 4.1.0) allocated 216 to 240 B and took 38 to 49 ns.
- **`ValueTask`:** this library allocated nothing and took 14 to 18 ns, where CSharpFunctionalExtensions and Funcky (since 4.1.0),
  the only other ones with `ValueTask` extension methods, took 56 to 81 ns (3.2 to 5.6 times as long), also without allocating.
  Awaiting first was as cheap as the extension methods.
- **A synchronous maybe followed by an asynchronous step** allocated 72 B in this library and CSharpFunctionalExtensions;
  checking the maybe and awaiting by hand allocated nothing and took 44 to 50 % less time.
- **Asking a maybe a question and collecting the values of several** (`Any`, `Choose`) show no difference that is worth a decision:
  the questions took 2.3 ns or less for every library, and `Choose` 25 to 39 ns for every library except Funcky,
  whose `WhereSelect` took 40 and 55 ns.
- **Value type and reference type behave alike.** The struct libraries allocate nothing in either, apart from Optional.
  The reference versions are slower in CSharpFunctionalExtensions, LanguageExt and Funcky, which we did not investigate.

### Caveats

- **One machine, one configuration.** The numbers are from one Windows machine and .NET 10.
  The previous full run (2026-11-20, .NET 10.0.15, the same machine and settings) differs from this one by a median of 13 % per cell
  (122 timings compared, without Funcky, whose version changed); for the 86 timings of 2 ns or more the median is 14 % and the worst 29 %,
  and for the cells under 2 ns the worst is 549 % (OneOf, `int`, none: 0.0105 against 0.0681 ns; for this library the `int?` with a value
  went from 1.21 to 1.13 ns).
  The library code changed between the two runs (the .NET version did not), so this is not a pure repeat.
  A repeat on the same day, with the same code and only the Funcky package changed, differed by a median of 4 % (the worst cell of 2 ns or more
  was 20 %), so the noise within a session is much smaller than the difference between days.
  The runtime's tiered profile-guided optimization changes how well it inlines delegate calls. Do not read a rank from a 10 % difference.
- **The scenarios are small on purpose.** They isolate the maybe type, with `static` lambdas and no I/O. Real code spends its time elsewhere.
- **Equivalents are our choice**, and a library may have a faster way to do the same that we did not find.
- **No other runtime or platform.** Not Native AOT, not Linux or arm64. LanguageExt 5 (beta) is not included.
- **Delegates that capture variables allocate a closure** like in any C# code; use `static` lambdas on hot paths, as these benchmarks do.

Run them yourself (the whole suite takes about eight minutes; results differ by machine and runtime):

```shell
dotnet run -c Release --project benchmarks/Maybe.Benchmarks -- --filter "*"
dotnet run -c Release --project benchmarks/Maybe.Benchmarks -- --filter "*SyncSuccess*"
```
