using BenchmarkDotNet.Attributes;
using Funcky.Monads;

namespace Wyzely.Benchmarks;

public partial class ValueTaskReceiver
{
    private static readonly Exception FunckyRejected = new InvalidOperationException("Rejected.");

    // Funcky has Select and SelectMany for ValueTask<Result<T>> (since 4.1.0) but no Ensure: the check is a SelectMany step.
    [Benchmark]
    [BenchmarkCategory("Value")]
    public async ValueTask<int> FunckyLib()
    {
        var result = await new ValueTask<Result<int>>(Result.Ok(_number))
            .Select(static x => x + 1)
            .SelectMany(static x => x > 0 ? Result.Ok(x) : Result<int>.Error(FunckyRejected))
            .SelectMany(static x => Result.Ok(x * 2));

        return result.Match(static _ => -1, static x => x);
    }

    [Benchmark]
    [BenchmarkCategory("Reference")]
    public async ValueTask<int> FunckyRef()
    {
        var result = await new ValueTask<Result<Customer>>(Result.Ok(_customer))
            .Select(static c => c.Name)
            .SelectMany(static n => n.Length > 0 ? Result.Ok(n) : Result<string>.Error(FunckyRejected))
            .SelectMany(static n => Result.Ok(n));

        return result.Match(static _ => -1, static n => n.Length);
    }
}
