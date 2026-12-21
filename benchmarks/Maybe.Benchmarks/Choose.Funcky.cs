using BenchmarkDotNet.Attributes;
using Funcky.Extensions;
using Funcky.Monads;

namespace Wyzely.Functional.MaybeBenchmarks;

public partial class Choose
{
    // Funcky calls Choose WhereSelect: on a sequence of options it keeps the values of the ones that have one.
    private readonly Option<int>[] _funckylibNumbers = FunckyLibMake(Data.Number);
    private readonly Option<string>[] _funckylibNames = FunckyLibMake(Data.Customer.Name);

    [Benchmark]
    [BenchmarkCategory("Value")]
    public int FunckyLib() => Total(_funckylibNumbers.WhereSelect());

    [Benchmark]
    [BenchmarkCategory("Reference")]
    public int FunckyLibRef() => Total(_funckylibNames.WhereSelect());

    private static Option<T>[] FunckyLibMake<T>(T value)
        where T : notnull
    {
        var maybes = new Option<T>[Count];

        for (var index = 0; index < Count; index++)
        {
            maybes[index] = index % 2 == 0 ? Option.Some(value) : Option<T>.None;
        }

        return maybes;
    }
}
