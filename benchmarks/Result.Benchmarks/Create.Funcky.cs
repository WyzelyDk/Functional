using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Funcky.Monads;

namespace Wyzely.Benchmarks;

public partial class Create
{
    [Benchmark]
    [BenchmarkCategory("Value")]
    public int FunckyLib() => MakeFuncky(_number).Match(static _ => -1, static x => x);

    [Benchmark]
    [BenchmarkCategory("Reference")]
    public int FunckyRef() => MakeFunckyRef(_customer).Match(static _ => -1, static c => c.Name.Length);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Result<int> MakeFuncky(int value) => Result.Ok(value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Result<Customer> MakeFunckyRef(Customer value) => Result.Ok(value);
}
