using System.Runtime.CompilerServices;

namespace Wyzely.Functional.ResultTests;

// These tests back the performance claims of the README with measurements.
public sealed class PerformanceTests
{
    // For ten completed value tasks. Before the fast path, Combine allocated 1,880 bytes (with a value) and 1,496 bytes (without) on net10.0,
    // a Task for each value task among them; the fast path allocates 512 and 208. The ceilings leave a little room and sit far under the old numbers.
    private const long CombineTypedCeiling = 600;
    private const long CombineUntypedCeiling = 300;

    // Eight results of an int: the list that holds the values is 32 B and its array of eight ints 56 B, and the enumerator of the source array
    // is another 32 B until the JIT has optimized the loop. Before the list was given its capacity up front it grew from none to four to
    // eight and allocated 128 B, 160 B with the enumerator.
    private const long ListOfEightInts = 128;

    private static readonly Error Rejected = Error.Create("Rejected.");
    private static readonly Task<Result<int>> CompletedResult = Task.FromResult(Result.Success(43));
    private static readonly Task<string> CompletedText = Task.FromResult("done");

    [Fact]
    internal void A_result_without_a_value_is_exactly_one_reference_wide()
    {
        Assert.Equal(nint.Size, Unsafe.SizeOf<Result>());
    }

    [Fact]
    internal void A_result_with_a_reference_value_is_exactly_two_references_wide()
    {
        Assert.Equal(2 * nint.Size, Unsafe.SizeOf<Result<string>>());
    }

    [Fact]
    internal void A_synchronous_bind_with_a_task_delegate_hands_back_the_task_of_the_delegate_without_allocating()
    {
        var handedBack = Result.Success(1).Bind(static _ => CompletedResult);

        HandBackTasks(10);
        var allocated = AllocationProbe.Smallest(() => HandBackTasks(1_000));

        Assert.Multiple(
            () => Assert.Same(CompletedResult, handedBack),
            () => Assert.Equal(0, allocated));
    }

    [Fact]
    internal void A_synchronous_match_with_task_delegates_hands_back_the_task_of_the_delegate()
    {
        var onSuccess = Result.Success(1).Match(static _ => CompletedText, static _ => CompletedText);
        var onFailure = Result.Failure<int>(Rejected).Match(static _ => CompletedText, static _ => CompletedText);

        Assert.Multiple(
            () => Assert.Same(CompletedText, onSuccess),
            () => Assert.Same(CompletedText, onFailure));
    }

    [Fact]
    internal void An_untyped_result_is_a_single_reference()
    {
        Assert.Equal(Unsafe.SizeOf<object>(), Unsafe.SizeOf<Result>());
    }

    [Fact]
    internal void A_typed_result_is_the_value_next_to_a_single_reference()
    {
        Assert.Multiple(
            () => Assert.Equal(2 * Unsafe.SizeOf<object>(), Unsafe.SizeOf<Result<int>>()),
            () => Assert.Equal(2 * Unsafe.SizeOf<object>(), Unsafe.SizeOf<Result<object>>()));
    }

    [Fact]
    internal void Binding_a_completed_task_to_a_successful_result_without_a_value_allocates_nothing()
    {
        RunCompletedBinds(10);

        var allocated = AllocationProbe.Smallest(() => RunCompletedBinds(1_000), out var succeeded);

        Assert.Multiple(
            () => Assert.True(succeeded),
            () => Assert.Equal(0, allocated));
    }

    [Fact]
    internal async Task Binding_a_completed_task_to_a_failed_result_without_a_value_still_returns_that_failure()
    {
        var outcome = await CompletedResult.Bind(static _ => Result.Failure(Rejected));

        Assert.Same(Rejected, outcome.GetError());
    }

    [Fact]
    internal void A_successful_synchronous_chain_allocates_nothing()
    {
        RunSuccessfulChain(10);

        var allocated = AllocationProbe.Smallest(() => RunSuccessfulChain(1_000), out var sum);

        Assert.Multiple(
            () => Assert.Equal(0, allocated),
            () => Assert.True(sum > 0));
    }

    [Fact]
    internal void Converting_a_value_or_an_error_to_a_result_allocates_nothing()
    {
        ConvertValues(10);
        ConvertErrors(10);

        var valueBytes = AllocationProbe.Smallest(() => ConvertValues(1_000), out var successes);
        var errorBytes = AllocationProbe.Smallest(() => ConvertErrors(1_000), out var failures);

        Assert.Multiple(
            () => Assert.Equal(0, valueBytes),
            () => Assert.Equal(1_000, successes),
            () => Assert.Equal(0, errorBytes),
            () => Assert.Equal(1_000, failures));
    }

    [Fact]
    internal void BindZip_and_the_tuple_steps_allocate_nothing_on_the_success_path()
    {
        RunTupleSteps(10);

        var allocated = AllocationProbe.Smallest(() => RunTupleSteps(1_000), out var sum);

        Assert.Multiple(
            () => Assert.Equal(0, allocated),
            () => Assert.True(sum > 0));
    }

    [Fact]
    internal void EnsureNotNull_and_SuccessIfNotNull_allocate_nothing_on_the_success_path()
    {
        RunNullChecks(10);

        var allocated = AllocationProbe.Smallest(() => RunNullChecks(1_000), out var sum);

        Assert.Multiple(
            () => Assert.Equal(0, allocated),
            () => Assert.True(sum > 0));
    }

    [Fact]
    internal void Creating_and_inspecting_results_allocates_nothing()
    {
        Inspect(10);

        var allocated = AllocationProbe.Smallest(() => Inspect(1_000));

        Assert.Equal(0, allocated);
    }

    // A completed receiver and a synchronous delegate: the library answers with a completed task of a result without a value,
    // which is the same task every time.
    [Fact]
    internal void Combining_completed_value_tasks_allocates_less_than_a_task_for_each_of_them()
    {
        var tasks = CompletedValueTasks(10);
        CombineCompleted(tasks);

        var allocated = AllocationProbe.Smallest(() => CombineCompleted(tasks), out var combined);

        Assert.Multiple(
            () => Assert.Equal(10, combined.GetValue().Count),
            () => Assert.InRange(allocated, 0, CombineTypedCeiling));
    }

    [Fact]
    internal void Combining_completed_value_tasks_without_a_value_allocates_less_than_a_task_for_each_of_them()
    {
        var tasks = CompletedUntypedValueTasks(10);
        CombineCompleted(tasks);

        var allocated = AllocationProbe.Smallest(() => CombineCompleted(tasks), out var combined);

        Assert.Multiple(
            () => Assert.True(combined.IsSuccess),
            () => Assert.InRange(allocated, 0, CombineUntypedCeiling));
    }

    [Fact]
    internal void Combining_completed_value_tasks_hands_back_a_value_task_that_is_already_completed()
    {
        var typed = Result.Combine(CompletedValueTasks(3));
        var untyped = Result.Combine(CompletedUntypedValueTasks(3));

        Assert.Multiple(
            () => Assert.True(typed.IsCompletedSuccessfully),
            () => Assert.True(untyped.IsCompletedSuccessfully));
    }

    [Fact]
    internal void Combining_eight_successful_results_allocates_only_the_list_of_their_values()
    {
        var results = Enumerable.Repeat(Result.Success(43), 8).ToArray();
        Result.Combine(results);

        var allocated = AllocationProbe.Smallest(() => Result.Combine(results), out var combined);

        Assert.Multiple(
            () => Assert.Equal(8, combined.GetValue().Count),
            () => Assert.InRange(allocated, 0, ListOfEightInts));
    }

    [Fact]
    internal void Combining_eight_results_of_which_one_failed_allocates_no_more_than_for_eight_successes()
    {
        var results = Enumerable.Repeat(Result.Success(43), 8).ToArray();
        results[4] = Result.Failure<int>(Rejected);
        Result.Combine(results);

        var allocated = AllocationProbe.Smallest(() => Result.Combine(results), out var combined);

        Assert.Multiple(
            () => Assert.Same(Rejected, combined.GetError()),
            () => Assert.InRange(allocated, 0, ListOfEightInts));
    }

    [Fact]
    internal void Combining_eight_results_without_a_value_of_which_one_failed_allocates_nothing_for_the_error()
    {
        var results = Enumerable.Repeat(Result.Success(), 8).ToArray();
        results[4] = Result.Failure(Rejected);
        Result.Combine(results);

        var allocated = AllocationProbe.Smallest(() => Result.Combine(results), out var combined);

        Assert.Multiple(
            () => Assert.Same(Rejected, combined.GetError()),
            () => Assert.InRange(allocated, 0, 32));
    }

    [Fact]
    internal void Aggregating_a_single_error_that_is_not_an_aggregate_allocates_nothing_for_the_result()
    {
        var errors = new[] { Rejected };
        Error.Aggregate(errors);

        var allocated = AllocationProbe.Smallest(() => Error.Aggregate(errors), out var aggregate);

        Assert.Multiple(
            () => Assert.Same(Rejected, aggregate),
            () => Assert.InRange(allocated, 0, 32));
    }

    [Fact]
    internal void Partitioning_eight_successful_results_allocates_only_the_list_of_their_values()
    {
        var results = Enumerable.Repeat(Result.Success(43), 8).ToArray();
        results.Partition();

        var allocated = AllocationProbe.Smallest(() => results.Partition(), out var partitioned);

        Assert.Multiple(
            () => Assert.Equal(8, partitioned.Values.Count),
            () => Assert.Empty(partitioned.Errors),
            () => Assert.InRange(allocated, 0, ListOfEightInts));
    }

    // The error of the one result that failed is the error of the zipped result, as it is: the params array of the failure helper and the list
    // it built to find that out were 184 B for nothing.
    [Fact]
    internal void Zipping_with_one_failed_result_hands_back_its_error_without_allocating()
    {
        var failed = Result.Failure<int>(Rejected);
        var one = Result.Success(1);
        var two = Result.Success(2);
        var three = Result.Success(3);
        var four = Result.Success(4);
        failed.Zip(one);
        one.Zip(two, failed, three, four);

        var arityTwo = AllocationProbe.Smallest(() => failed.Zip(one), out var zippedTwo);
        var arityFive = AllocationProbe.Smallest(() => one.Zip(two, failed, three, four), out var zippedFive);

        Assert.Multiple(
            () => Assert.Same(Rejected, zippedTwo.GetError()),
            () => Assert.Same(Rejected, zippedFive.GetError()),
            () => Assert.Equal(0, arityTwo),
            () => Assert.Equal(0, arityFive));
    }

    private static Result<IReadOnlyList<int>> CombineCompleted(ValueTask<Result<int>>[] tasks) => Result.Combine(tasks).GetAwaiter().GetResult();

    private static Result CombineCompleted(ValueTask<Result>[] tasks) => Result.Combine(tasks).GetAwaiter().GetResult();

    private static ValueTask<Result<int>>[] CompletedValueTasks(int count)
    {
        var tasks = new ValueTask<Result<int>>[count];

        for (var index = 0; index < count; index++)
        {
            tasks[index] = new ValueTask<Result<int>>(Result.Success(index));
        }

        return tasks;
    }

    private static ValueTask<Result>[] CompletedUntypedValueTasks(int count)
    {
        var tasks = new ValueTask<Result>[count];

        for (var index = 0; index < count; index++)
        {
            tasks[index] = new ValueTask<Result>(Result.Success());
        }

        return tasks;
    }

    private static int ConvertValues(int iterations)
    {
        var successes = 0;

        for (var i = 0; i < iterations; i++)
        {
            Result<int> result = i;
            successes += result.IsSuccess ? 1 : 0;
        }

        return successes;
    }

    private static int ConvertErrors(int iterations)
    {
        var failures = 0;

        for (var i = 0; i < iterations; i++)
        {
            Result<int> result = Rejected;
            failures += result.IsFailure ? 1 : 0;
        }

        return failures;
    }

    private static bool RunCompletedBinds(int iterations)
    {
        var succeeded = true;

        for (var index = 0; index < iterations; index++)
        {
            succeeded &= CompletedResult.Bind(static _ => Result.Success()).Result.IsSuccess;
        }

        return succeeded;
    }

    private static long RunTupleSteps(int iterations)
    {
        long sum = 0;

        for (var index = 1; index <= iterations; index++)
        {
            var pair = Result.Success(index).BindZip(static value => Result.Success(value + 1));
            var triple = pair.BindZip(static values => Result.Success(values.Item1 + values.Item2));
            var total = triple.Map(static (first, second, third) => first + second + third).Bind(static value => Result.Success(value));

            sum += total.GetValue();
        }

        return sum;
    }

    private static long RunNullChecks(int iterations)
    {
        long sum = 0;

        for (var index = 1; index <= iterations; index++)
        {
            var number = Result.Success<int?>(index).EnsureNotNull(Rejected);
            var text = Result.Success<string?>("abc").EnsureNotNull(static () => Rejected);
            var created = Result.SuccessIfNotNull((int?)index, Rejected);

            sum += number.GetValue() + text.GetValue().Length + created.GetValue();
        }

        return sum;
    }

    private static long RunSuccessfulChain(int iterations)
    {
        long sum = 0;

        for (var index = 1; index <= iterations; index++)
        {
            var result = Result.Success(index)
                .Map(static value => value + 1)
                .Ensure(static value => value > 0, Rejected)
                .Ensure(static value => value > 0, static _ => Rejected)
                .Ensure(static value => value > 0, static _ => "Rejected.")
                .MapIf(static value => value > 0, static value => value + 1)
                .BindIf(true, static value => Result.Success(value))
                .TapIf(static () => true, static _ => { })
                .EnsureIf(static value => value > 0, static _ => Result.Success())
                .TapErrorIf(static _ => true, static _ => { })
                .MapTry(static value => value)
                .BindTry(static value => Result.Success(value))
                .TapTry(static _ => { })
                .Tap(static () => { })
                .EnsureNot(static value => value < 0, Rejected)
                .EnsureNot(static value => value < 0, "Negative.")
                .Bind(static value => Result.Success(value * 2))
                .Tap(static _ => { })
                .Ensure(static value => Result.SuccessIf(value > 0, Rejected))
                .MapError(static error => error);

            sum += result.Match(static value => value, static _ => 0);
        }

        return sum;
    }

    private static void HandBackTasks(int iterations)
    {
        for (var index = 0; index < iterations; index++)
        {
            _ = Result.Success(index).Bind(static _ => CompletedResult);
        }
    }

    private static void Inspect(int iterations)
    {
        for (var index = 0; index < iterations; index++)
        {
            var ok = Result.Success(index);
            var failed = Result.Failure<int>(Rejected);

            if (!ok.IsSuccess || !failed.IsFailure || ok.ValueOr(0) != index || failed.ValueOr(-1) != -1)
            {
                throw new InvalidOperationException("Unexpected state.");
            }
        }
    }
}
