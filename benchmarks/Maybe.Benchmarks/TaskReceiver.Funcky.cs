using BenchmarkDotNet.Attributes;
using Funcky.Monads;

namespace Wyzely.Functional.MaybeBenchmarks;

public partial class TaskReceiver
{
    private readonly Task<Option<int>> _funckyTask = Task.FromResult(Option.Some(Data.Number));
    private readonly Task<Option<Customer>> _funckyTaskRef = Task.FromResult(Option.Some(Data.Customer));

    // Funcky has Select and SelectMany for Task<Option<T>> (since 4.1.0) but no Where: the filter is a SelectMany step.
    [Benchmark]
    [BenchmarkCategory("Value")]
    public async ValueTask<int> FunckyLib()
    {
        var option = await _funckyTask
            .Select(static x => x + 1)
            .SelectMany(static x => x > 0 ? Option.Some(x) : Option<int>.None)
            .SelectMany(static x => Option.Some(x * 2));

        return option.Match(none: static () => -1, some: static x => x);
    }

    [Benchmark]
    [BenchmarkCategory("Reference")]
    public async ValueTask<int> FunckyRef()
    {
        var option = await _funckyTaskRef
            .Select(static c => c.Name)
            .SelectMany(static n => n.Length > 0 ? Option.Some(n) : Option<string>.None)
            .SelectMany(static n => Option.Some(n));

        return option.Match(none: static () => -1, some: static n => n.Length);
    }
}
