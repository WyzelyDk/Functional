using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace Wyzely.Functional.ResultTests;

// Every code sample of the README is a test here, so the documentation cannot silently rot.
public sealed class ReadmeExamplesTests
{
    [Fact]
    internal void The_comparer_example_compares_successes_ignoring_case()
    {
        var same = Result.Success("Ada").Equals(Result.Success("ADA"), StringComparer.OrdinalIgnoreCase);

        Assert.True(same);
    }

    [Fact]
    internal void The_quick_start_example_works()
    {
        var message = ParseAge("42")
            .Ensure(age => age >= 18, Error.Validation("Must be an adult."))
            .Map(age => $"Welcome, age {age}.")
            .Match(text => text, error => $"Rejected: {error}");

        var rejected = ParseAge("abc").Match(age => "ok", error => $"Rejected: {error}");

        Assert.Multiple(
            () => Assert.Equal("Welcome, age 42.", message),
            () => Assert.Equal("Rejected: 'abc' is not a number.", rejected));
    }

    [Fact]
    internal void The_conditional_steps_example_runs_each_step_only_when_its_condition_holds()
    {
        var isMember = true;
        var couponIsValid = false;

        var price = Result.Success(100)
            .MapIf(isMember, static value => value * 9 / 10)
            .BindIf(() => couponIsValid, static value => Result.Success(value - 5))
            .EnsureIf(static value => value > 50, static value => Result.SuccessIf(value < 1000, "Needs approval."));

        Assert.Equal(90, price.GetValue());
    }

    [Fact]
    internal void The_try_steps_example_turns_the_exception_of_a_delegate_into_a_failure()
    {
        var address = Result.Success("not a web address")
            .MapTry(static text => new Uri(text), static (UriFormatException exception) => Error.Validation("The address is not valid."));

        Assert.Equal("The address is not valid.", address.GetError().Message);
    }

    [Fact]
    internal void The_not_null_example_turns_a_nullable_result_into_a_plain_one()
    {
        var name = Result.Success<string?>(null)
            .EnsureNotNull(Error.NotFound("No such customer."));

        Assert.Equal("No such customer.", name.GetError().Message);
    }

    [Fact]
    internal void The_tuple_steps_example_keeps_a_value_next_to_the_next_one()
    {
        var line = Result.Success(3)
            .BindZip(static quantity => Result.Success(quantity * 5))
            .Map(static (quantity, price) => $"{quantity} for {price}");

        Assert.Equal("3 for 15", line.GetValue());
    }

    [Fact]
    internal async Task The_throwing_example_leaves_the_railway_with_an_exception_of_your_own_type()
    {
        var id = Result.Success(7)
            .GetValueOrThrow(static error => new KeyNotFoundException(error.Message));

        var port = Result.Success(8080).GetValueOrThrow();

        var code = await Task.FromResult(Result.Success("A12"))
            .Map(static text => text.ToLowerInvariant())
            .GetValueOrThrow();

        var failed = Record.Exception(() => Result.Failure<int>(Error.NotFound("No such order."))
            .GetValueOrThrow(static error => new KeyNotFoundException(error.Message)));

        Assert.Multiple(
            () => Assert.Equal(7, id),
            () => Assert.Equal(8080, port),
            () => Assert.Equal("a12", code),
            () => Assert.Equal("No such order.", Assert.IsType<KeyNotFoundException>(failed).Message));
    }

    [Fact]
    internal async Task The_stream_example_turns_the_result_of_a_list_into_a_stream_of_results_and_combines_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var found = Result.Success<IReadOnlyList<string>>(["a.txt", "bb.txt"]);

        var lengths = await found
            .BindEach(static async name =>
            {
                await Task.Yield();

                return Result.Success(name.Length);
            })
            .Combine(cancellationToken);

        Assert.Equal([5, 6], lengths.GetValue());
    }

    [Fact]
    internal void The_convert_failure_example_passes_a_failure_on_as_a_failure_of_another_type()
    {
        static Result<string> Describe(Result<int> found)
        {
            if (found.IsFailure)
            {
                return found.ConvertFailure<string>();
            }

            return Result.Success($"Found {found.GetValue()}.");
        }

        var error = Error.NotFound("No such order.");

        Assert.Multiple(
            () => Assert.Same(error, Describe(Result.Failure<int>(error)).GetError()),
            () => Assert.Equal("Found 7.", Describe(Result.Success(7)).GetValue()));
    }

    [Fact]
    internal async Task The_combine_in_order_example_runs_the_steps_one_at_a_time()
    {
        var log = new List<string>();

        async Task<Result> StepAsync(string name)
        {
            log.Add($"start {name}");
            await Task.Yield();
            log.Add($"end {name}");

            return Result.Success();
        }

        var outcome = await new[] { "a", "b" }.Select(StepAsync).CombineInOrder();

        Assert.Multiple(
            () => Assert.True(outcome.IsSuccess),
            () => Assert.Equal(["start a", "end a", "start b", "end b"], log));
    }

    [Fact]
    internal void The_first_failure_example_does_not_run_the_check_after_the_first_failure()
    {
        var checks = 0;

        Result Check(Result result)
        {
            checks++;

            return result;
        }

        var outcome = new[] { Result.Failure("Rejected."), Result.Success() }.Select(Check).FirstFailureOrSuccess();

        Assert.Multiple(
            () => Assert.True(outcome.IsFailure),
            () => Assert.Equal(1, checks));
    }

    [Fact]
    internal void The_context_frame_example_keeps_the_values_of_a_frame_as_details_that_can_be_redacted()
    {
        var error = Error.Create("Upload failed.")
            .WithContext("Mail to {Email}", "Email", "anna@example.com", isSensitive: true)
            .WithContext("Checkout of order {OrderId}", "OrderId", 7);

        Assert.Multiple(
            () => Assert.Equal("Checkout of order 7: Mail to anna@example.com: Upload failed.", error.ToString()),
            () => Assert.Equal("Checkout of order 7: Mail to ***: Upload failed.", error.ToRedactedString()),
            () => Assert.Equal("Checkout of order {OrderId}", error.Context[0].Template));
    }

    [Fact]
    internal async Task The_async_chain_example_mixes_task_and_value_task_steps()
    {
        var outcome = await FindOrderAsync(7)
            .Ensure(order => order.IsOpen, Error.Conflict("The order is closed."))
            .Bind(ChargeAsync)
            .Map(receipt => receipt.Number)
            .MapError(error => error.WithContext("Checkout"));

        var closed = await FindOrderAsync(8)
            .Ensure(order => order.IsOpen, Error.Conflict("The order is closed."))
            .Bind(ChargeAsync)
            .MapError(error => error.WithContext("Checkout"));

        Assert.Multiple(
            () => Assert.Equal("R-7", outcome.GetValue()),
            () => Assert.Equal("Checkout: The order is closed.", closed.GetError().ToString()));
    }

    [Fact]
    internal void The_error_example_renders_templates_details_and_context()
    {
        var error = Error.NotFound("Order {OrderId} of {Customer} was not found.")
            .WithDetail("OrderId", 7)
            .WithDetail("Customer", "anna@example.com", isSensitive: true)
            .WithCode("ORDER_NOT_FOUND")
            .WithContext("Checkout");

        Assert.Multiple(
            () => Assert.Equal("Checkout: Order 7 of anna@example.com was not found.", error.ToString()),
            () => Assert.Equal("Checkout: Order 7 of *** was not found.", error.ToRedactedString()),
            () => Assert.Equal("Order 7 of anna@example.com was not found.", error.Message),
            () => Assert.Equal("Order {OrderId} of {Customer} was not found.", error.Template),
            () => Assert.Equal(ErrorKind.NotFound, error.Kind));
    }

    [Fact]
    internal void The_combine_example_reports_every_failure()
    {
        Result[] checks = [Result.Success(), Result.Failure("Name is missing."), Result.Failure("Email is invalid.")];

        var combined = Result.Combine(checks);

        Assert.Equal("Name is missing., Email is invalid.", combined.GetError().Message);
    }

    [Fact]
    internal void The_partition_example_keeps_the_successes()
    {
        IEnumerable<Result<int>> results = [Result.Success(1), Result.Failure<int>("bad"), Result.Success(3)];

        var (values, errors) = results.Partition();

        Assert.Multiple(
            () => Assert.Equal([1, 3], values),
            () => Assert.Single(errors));
    }

    [Fact]
    internal async Task The_parallel_example_processes_all_items_in_order()
    {
        var result = await new[] { "a", "bb", "ccc" }.SelectInParallel(
            async (text, token) =>
            {
                await Task.Delay(1, token);

                return Result.Success(text.Length);
            },
            maxDegreeOfParallelism: 2,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3], result.GetValue());
    }

    [Fact]
    internal void The_try_example_turns_exceptions_into_results()
    {
        var result = Result.Try(() => int.Parse("not a number", CultureInfo.InvariantCulture));

        Assert.Multiple(
            () => Assert.True(result.IsFailure),
            () => Assert.IsType<FormatException>(result.GetError().Exception));
    }

    // docs/result/getting-started.md
    [Fact]
    [SuppressMessage("Style", "JSON001:Invalid JSON pattern", Justification = "This is a test case for invalid JSON.")]
    internal async Task The_typed_try_example_catches_one_kind_of_exception_and_narrows_it_with_a_condition()
    {
        using var source = new CancellationTokenSource();
        var cancellationToken = source.Token;

        var order = Result.Try(
            () => JsonSerializer.Deserialize<Order>("not json"),
            (JsonException exception) => Error.FromException(exception, "The order is not valid JSON."));

        var response = await Result.Try(
            static async () =>
            {
                await Task.Yield();

                throw new OperationCanceledException();
            },
            (OperationCanceledException exception) => Error.Timeout("The request timed out.").WithException(exception),
            when: _ => !cancellationToken.IsCancellationRequested);

        Assert.Multiple(
            () => Assert.Equal("The order is not valid JSON.", order.GetError().Message),
            () => Assert.IsType<JsonException>(order.GetError().Exception),
            () => Assert.Equal(ErrorKind.Timeout, response.GetError().Kind));
    }

    [Fact]
    internal void The_linq_example_chains_independent_lookups()
    {
        var total = from price in Result.Success(40)
                    from tax in Result.Success(2)
                    select price + tax;

        Assert.Equal(42, total.GetValue());
    }

    [Fact]
    internal void The_safety_example_counts_a_default_result_as_a_success()
    {
        Result unfilled = default;

        Assert.Multiple(
            () => Assert.Equal("Success", unfilled.ToString()),
            () => Assert.True(unfilled.IsSuccess));
    }

    // The async page: tasks are started first, awaited, and then zipped.
    [Fact]
    internal async Task The_zip_and_tasks_example_zips_the_results_of_two_started_operations()
    {
        var customer = Task.FromResult(Result.Success("Ada"));
        var stock = Task.FromResult(Result.Failure<int>("No stock."));

        var pair = (await customer).Zip(await stock);

        Assert.Equal("No stock.", pair.GetError().Message);
    }

    [Fact]
    internal void The_zip_and_flatten_examples_combine_and_unnest_results()
    {
        var triple = Result.Success(1).Zip(Result.Success("a"), Result.Success(true));
        var flat = Result.Success(Result.Success(5)).Flatten();
        var failed = Result.Failure<int>("x").Zip(Result.Failure<string>("y"));

        Assert.Multiple(
            () => Assert.Equal((1, "a", true), triple.GetValue()),
            () => Assert.Equal(5, flat.GetValue()),
            () => Assert.Equal("x, y", failed.GetError().Message));
    }

    [Fact]
    internal void The_hand_written_result_sketch_counts_a_default_as_a_success()
    {
        var unfilled = default(SimpleResult<int>);
        var failed = SimpleResult<int>.Fail("no");

        Assert.Multiple(
            () => Assert.True(unfilled.IsSuccess),
            () => Assert.Equal(6, SimpleResult<int>.Ok(5).Map(static value => value + 1).Match(static value => value, static _ => 0)),
            () => Assert.Equal(-1, failed.Bind(static value => SimpleResult<int>.Ok(value)).Match(static value => value, static _ => -1)));
    }

    [Fact]
    internal async Task The_value_or_example_takes_a_value_or_a_function_that_is_run_only_for_a_failure()
    {
        var quantity = await Task.FromResult(Result.Failure<int>("No stock."))
            .ValueOr(0);

        var label = Result.Failure<string>("No stock.")
            .ValueOr(static error => $"unavailable: {error.Message}");

        Assert.Multiple(
            () => Assert.Equal(0, quantity),
            () => Assert.Equal("unavailable: No stock.", label));
    }

    [Fact]
    internal void The_or_else_example_takes_over_with_a_value_or_with_an_alternative_result()
    {
        var count = Result.Failure<int>("No stock.")
            .OrElse(static () => 0);

        var length = Result.Failure<int>("No stock.")
            .OrElse(static error => Result.Success(error.Message.Length));

        Assert.Multiple(
            () => Assert.Equal(0, count.GetValue()),
            () => Assert.Equal(9, length.GetValue()));
    }

    [Fact]
    internal void The_implicit_conversions_example_turns_a_value_into_a_success_and_an_error_into_a_failure()
    {
        var accepted = Quantity("12");
        var rejected = Quantity("many");
        var hazard = IsActive();

        Assert.Multiple(
            () => Assert.Equal(12, accepted.GetValue()),
            () => Assert.Equal("'many' is not a number.", rejected.GetError().Message),
            () => Assert.True(hazard.IsSuccess),
            () => Assert.False(hazard.GetValue()));
    }

    [Fact]
    internal void The_serialization_example_maps_a_result_to_a_response_of_your_own_before_it_is_serialized()
    {
        var created = Result.Success(42).Match(
            static id => new OrderResponse(id, null),
            static error => new OrderResponse(null, error.Message));
        var rejected = Result.Failure<int>(Error.NotFound("No such order.")).Match(
            static id => new OrderResponse(id, null),
            static error => new OrderResponse(null, error.Message));

        Assert.Multiple(
            () => Assert.Equal(/*lang=json,strict*/ "{\"OrderId\":42,\"Problem\":null}", JsonSerializer.Serialize(created)),
            () => Assert.Equal(/*lang=json,strict*/ "{\"OrderId\":null,\"Problem\":\"No such order.\"}", JsonSerializer.Serialize(rejected)));
    }

    // The snippets of docs/result/testing.md: the code under test is Prices, at the end of this class.
    [Fact]
    internal void The_testing_recipe_asserts_the_state_and_the_value_of_a_success()
    {
        var result = Prices.Find("apple");

        Assert.True(result.IsSuccess);
        Assert.Equal(2.5m, result.GetValue());
    }

    [Fact]
    internal void The_testing_recipe_asserts_the_kind_the_code_and_the_message_of_an_error()
    {
        var result = Prices.Find("pear");

        Assert.True(result.IsFailure);
        var error = result.GetError();
        Assert.Equal(ErrorKind.NotFound, error.Kind);
        Assert.Equal("NO_PRICE", error.Code);
        Assert.Equal("No price for pear.", error.Message);
    }

    [Fact]
    internal void The_testing_recipe_compares_a_whole_result()
    {
        Assert.Equal(Result.Success(2.5m), Prices.Find("apple"));
        Assert.Equal(Result.Failure<decimal>(Prices.NoPrice("pear")), Prices.Find("pear"));
    }

    [Fact]
    internal async Task The_testing_recipe_awaits_a_method_that_returns_a_task_of_a_result()
    {
        var result = await Prices.FindAsync("apple");

        Assert.Equal(Result.Success(2.5m), result);
    }

    [Fact]
    internal void The_testing_recipe_shows_that_a_chain_stops_at_the_first_failure()
    {
        var calls = 0;

        var result = Prices.Find("pear")
            .Map(static price => price * 2)
            .Tap(_ => calls++);

        Assert.Equal(0, calls);
        Assert.Equal(ErrorKind.NotFound, result.GetError().Kind);
    }

    [Fact]
    internal void The_testing_recipe_shows_a_failure_as_text_when_an_assertion_prints_it()
    {
        Assert.Equal("Failure: No price for pear.", Prices.Find("pear").ToString());
    }

    private static Result<int> Quantity(string text)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity))
        {
            return Error.Validation("'{Text}' is not a number.").WithDetail("Text", text);
        }

        return quantity;
    }

    private static Result<bool> IsActive() => false;

    private static Result<int> ParseAge(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var age)
            ? Result.Success(age)
            : Result.Failure<int>(Error.Validation("'{Text}' is not a number.").WithDetail("Text", text));

    private static Task<Result<Order>> FindOrderAsync(int id) => Task.FromResult(Result.Success(new Order(id, IsOpen: id != 8)));

    private static ValueTask<Result<Receipt>> ChargeAsync(Order order) => new(Result.Success(new Receipt("R-" + order.Id)));

    private readonly record struct SimpleResult<T>(T? Value, string? Error)
    {
        public bool IsSuccess => Error is null;

        public static SimpleResult<T> Ok(T value) => new(value, null);

        public static SimpleResult<T> Fail(string error) => new(default, error);

        public SimpleResult<TNext> Map<TNext>(Func<T, TNext> map) =>
            IsSuccess ? SimpleResult<TNext>.Ok(map(Value!)) : SimpleResult<TNext>.Fail(Error!);

        public SimpleResult<TNext> Bind<TNext>(Func<T, SimpleResult<TNext>> bind) =>
            IsSuccess ? bind(Value!) : SimpleResult<TNext>.Fail(Error!);

        public TOut Match<TOut>(Func<T, TOut> ok, Func<string, TOut> fail) => IsSuccess ? ok(Value!) : fail(Error!);
    }

    private sealed record Order(int Id, bool IsOpen);

    private sealed record Receipt(string Number);

    private sealed record OrderResponse(int? OrderId, string? Problem);

    private static class Prices
    {
        internal static Result<decimal> Find(string product) =>
            product == "apple" ? Result.Success(2.5m) : Result.Failure<decimal>(NoPrice(product));

        internal static Task<Result<decimal>> FindAsync(string product) => Task.FromResult(Find(product));

        internal static Error NoPrice(string product) =>
            Error.NotFound("No price for {Product}.").WithCode("NO_PRICE").WithDetail("Product", product);
    }
}
