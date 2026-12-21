using BenchmarkDotNet.Attributes;
using Funcky.Monads;

namespace Wyzely.Benchmarks;

public partial class SyncToAsync
{
    private static readonly Exception FunckyRejected = new InvalidOperationException("Rejected.");

    private static readonly Task<Result<int>> FunckyDone = Task.FromResult(Result.Ok(43));
    private static readonly Task<Result<string>> FunckyDoneRef = Task.FromResult(Result.Ok(Data.Customer.Name));

    [Benchmark]
    [BenchmarkCategory("Value")]
    public async ValueTask<int> FunckyLib()
    {
        var first = Result.Ok(_number);
        var second = first.Match(static _ => false, static _ => true) ? await FunckyDone : Result<int>.Error(FunckyRejected);

        return second.Match(static _ => -1, static x => x + 1);
    }

    [Benchmark]
    [BenchmarkCategory("Reference")]
    public async ValueTask<int> FunckyRef()
    {
        var first = Result.Ok(_customer);
        var second = first.Match(static _ => false, static _ => true) ? await FunckyDoneRef : Result<string>.Error(FunckyRejected);

        return second.Match(static _ => -1, static n => n.Length);
    }
}
