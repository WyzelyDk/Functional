using BenchmarkDotNet.Attributes;
using Funcky.Monads;

namespace Wyzely.Benchmarks;

public partial class Try
{
    [Benchmark]
    [BenchmarkCategory("ValueSuccess")]
    public int FunckyLib() => Result.Try(static () => Parse("21")).Match(static _ => -1, static x => x);

    [Benchmark]
    [BenchmarkCategory("ValueFailure")]
    public int FunckyFailure() => Result.Try(static () => Parse("x")).Match(static _ => -1, static x => x);

    [Benchmark]
    [BenchmarkCategory("ReferenceSuccess")]
    public int FunckyRef() => Result.Try(static () => Find("ada")).Match(static _ => -1, static c => c.Name.Length);

    [Benchmark]
    [BenchmarkCategory("ReferenceFailure")]
    public int FunckyRefFailure() => Result.Try(static () => Find(string.Empty)).Match(static _ => -1, static c => c.Name.Length);
}
