using System.Diagnostics.CodeAnalysis;

namespace Wyzely.Functional.ResultTests;

// An error is immutable, so every With... method copies it.
// The factories must therefore build their error in one go and not by creating one and copying it: a ready-made error costs exactly one object.
public sealed class ErrorAllocationTests
{
    private const int Iterations = 1_000;

    [Fact]
    internal void Unavailable_allocates_as_much_as_a_plain_error()
    {
        var plain = Allocated(static () => Error.Create("Down."));
        var unavailable = Allocated(static () => Error.Unavailable("Down."));

        Assert.Equal(plain, unavailable);
    }

    [Fact]
    internal void Timeout_allocates_as_much_as_a_plain_error()
    {
        var plain = Allocated(static () => Error.Create("Slow."));
        var timeout = Allocated(static () => Error.Timeout("Slow."));

        Assert.Equal(plain, timeout);
    }

    [Fact]
    internal void FromException_allocates_as_much_as_a_plain_error()
    {
        var exception = new InvalidOperationException("Bad.");

        var plain = Allocated(static () => Error.Create("Bad."));
        var fromException = Allocated(() => Error.FromException(exception));

        Assert.Equal(plain, fromException);
    }

    [Fact]
    internal void FromException_for_a_timeout_allocates_as_much_as_a_plain_error()
    {
        var exception = new TimeoutException("Slow.");

        var plain = Allocated(static () => Error.Create("Slow."));
        var fromException = Allocated(() => Error.FromException(exception));

        Assert.Equal(plain, fromException);
    }

    [Fact]
    [SuppressMessage("Sonar", "S3928", Justification = "The parameter name is made up on purpose.")]
    internal void FromException_reads_the_message_of_the_exception_only_once()
    {
        // An ArgumentException builds its message again on every read, so reading it twice shows up as an allocation.
        var exception = new ArgumentException("Bad.", "id");

        var plain = Allocated(() => Error.Create(exception.Message));
        var fromException = Allocated(() => Error.FromException(exception));

        Assert.Equal(plain, fromException);
    }

    [Fact]
    internal void A_frame_without_details_shares_the_empty_list_of_details_and_allocates_less_than_a_frame_with_one()
    {
        var error = Error.Create("Failed.");

        var plain = Allocated(() => error.WithContext("Order"));
        var withDetail = Allocated(() => error.WithContext("Order {Id}", "Id", 1));

        Assert.True(plain < withDetail, $"A frame without details allocated {plain} bytes and one with a detail {withDetail}.");
    }

    // The object of a plain error holds the template, the kind, the code, the exception, the flag and one reference to what only a rich error has
    // (details, context frames, children and the cached messages): 64 B on a 64-bit runtime. It was 96 B when each of those was a field of its own.
    [Fact]
    internal void A_plain_error_is_one_object_of_at_most_64_bytes()
    {
        var allocated = Allocated(static () => Error.Create("Down."));

        Assert.InRange(allocated / Iterations, 0, 64);
    }

    [Fact]
    internal void An_error_of_a_named_kind_is_one_object_of_at_most_64_bytes()
    {
        var allocated = Allocated(static () => Error.Create("Down.", ErrorKind.Unavailable));

        Assert.InRange(allocated / Iterations, 0, 64);
    }

    // A change of the code, the kind, the transient flag or the exception leaves the details, the context frames and the children as they were,
    // so the copy shares what the original holds for them and is one object of 64 B again, however rich the original was.
    [Fact]
    internal void Changing_the_code_of_a_rich_error_allocates_one_plain_object()
    {
        var error = Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json").WithContext("Import");

        var allocated = Allocated(() => error.WithCode("UPLOAD"));

        Assert.InRange(allocated / Iterations, 0, 64);
    }

    [Fact]
    internal void Changing_the_kind_the_flag_or_the_exception_of_a_rich_error_allocates_one_plain_object()
    {
        var error = Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json").WithContext("Import");
        var exception = new InvalidOperationException("Bad.");

        var kind = Allocated(() => error.WithKind(ErrorKind.Unavailable));
        var transient = Allocated(() => error.WithTransient());
        var withException = Allocated(() => error.WithException(exception));

        Assert.Multiple(
            () => Assert.InRange(kind / Iterations, 0, 64),
            () => Assert.InRange(transient / Iterations, 0, 64),
            () => Assert.InRange(withException / Iterations, 0, 64));
    }

    // The description of an error builds a closure for the frames, and an error without frames used to build it as well before it saw there was nothing to do.
    [Fact]
    internal void Describing_a_plain_error_allocates_nothing()
    {
        var error = Error.Create("Down.");
        var text = error.ToString();

        var toString = AllocatedBytes(() => error.ToString());
        var redacted = AllocatedBytes(() => error.ToRedactedString());

        Assert.Multiple(
            () => Assert.Same(error.Template, text),
            () => Assert.Equal(0, toString),
            () => Assert.Equal(0, redacted));
    }

    [Fact]
    internal void Comparing_two_rich_errors_allocates_nothing()
    {
        var left = Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json").WithContext("Import");
        var right = Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json").WithContext("Import");

        var equal = AllocatedBytes(() => left.Equals(right));

        Assert.Multiple(
            () => Assert.True(left.Equals(right)),
            () => Assert.Equal(0, equal));
    }

    // Rendering a message used to build a StringBuilder and a substring for each placeholder (about 250 B) for a text of 26 characters, which is 74 B.
    // What reading the message adds to creating the error is now the text itself.
    [Fact]
    internal void Reading_the_message_of_an_error_with_a_detail_allocates_little_more_than_the_text()
    {
        var created = AllocatedBytes(static () => Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json"));
        var rendered = AllocatedBytes(static () => _ = Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json").Message);
        var text = "Upload to a/b.json failed.";

        var added = (rendered - created) / Iterations;

        Assert.Multiple(
            () => Assert.Equal(text, Error.Create("Upload to {Path} failed.").WithDetail("Path", "a/b.json").Message),
            () => Assert.InRange(added, 0, 96));
    }

    [Fact]
    internal void Describing_an_error_with_context_frames_allocates_little_more_than_the_text()
    {
        var error = Error.Create("Upload failed.").WithContext("Import").WithContext("Checkout");
        _ = error.ToString();

        var allocated = AllocatedBytes(() => error.ToString());
        var text = error.ToString();

        // Every call builds the text again: Checkout: Import: Upload failed. (36 characters, 94 B), and nothing besides it.
        Assert.Multiple(
            () => Assert.Equal("Checkout: Import: Upload failed.", text),
            () => Assert.InRange(allocated / Iterations, 0, 96));
    }

    [Fact]
    internal void The_message_of_an_aggregate_error_allocates_little_more_than_the_text()
    {
        var aggregate = Error.Aggregate([Error.Create("First."), Error.Create("Second."), Error.Create("Third.")]);
        var message = aggregate.Message;

        var created = AllocatedBytes(() => Error.Aggregate([Error.Create("First."), Error.Create("Second."), Error.Create("Third.")]));
        var rendered = AllocatedBytes(() => _ = Error.Aggregate([Error.Create("First."), Error.Create("Second."), Error.Create("Third.")]).Message);

        Assert.Multiple(
            () => Assert.Equal("First., Second., Third.", message),
            () => Assert.InRange((rendered - created) / Iterations, 0, 96));
    }

    private static long AllocatedBytes(Action action)
    {
        for (var i = 0; i < 200; i++)
        {
            action();
        }

        var smallest = long.MaxValue;

        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < Iterations; i++)
            {
                action();
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return smallest;
    }

    // The smallest of several rounds: a one-off allocation from the runtime itself (compiling a method, say) must not decide the test.
    private static long Allocated(Func<Error> create)
    {
        for (var i = 0; i < 200; i++)
        {
            _ = create();
        }

        var smallest = long.MaxValue;

        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < Iterations; i++)
            {
                _ = create();
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return smallest;
    }
}
