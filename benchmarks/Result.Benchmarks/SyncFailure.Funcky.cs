using BenchmarkDotNet.Attributes;
using Funcky.Monads;

namespace Wyzely.Benchmarks;

public partial class SyncFailure
{
    private static readonly Exception FunckyRejected = new InvalidOperationException("Rejected.");

    [Benchmark]
    [BenchmarkCategory("Value")]
    public int FunckyLib() => Result.Ok(_number)
        .Select(static x => x + 1)
        .SelectMany(static x => x < 0 ? Result.Ok(x) : Result<int>.Error(FunckyRejected))
        .SelectMany(static x => Result.Ok(x * 2))
        .Match(static _ => -1, static x => x);

    [Benchmark]
    [BenchmarkCategory("Reference")]
    public int FunckyRef() => Result.Ok(_customer)
        .Select(static c => c.Name)
        .SelectMany(static n => n.Length > 100 ? Result.Ok(n) : Result<string>.Error(FunckyRejected))
        .SelectMany(static n => Result.Ok(n))
        .Match(static _ => -1, static n => n.Length);
}
