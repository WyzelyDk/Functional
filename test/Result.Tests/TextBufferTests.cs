using Wyzely.Functional.Internal;

namespace Wyzely.Functional.ResultTests;

public sealed class TextBufferTests
{
    [Fact]
    internal void Characters_that_outgrow_the_initial_memory_are_kept_in_a_rented_array()
    {
        Span<char> initial = stackalloc char[2];
        var buffer = new TextBuffer(initial);

        try
        {
            for (var index = 0; index < 100; index++)
            {
                buffer.Append((char)('a' + (index % 26)));
            }

            var text = buffer.ToString();

            Assert.Multiple(
                () => Assert.Equal(100, text.Length),
                () => Assert.StartsWith("abcdefghijklmnopqrstuvwxyzabc", text, StringComparison.Ordinal));
        }
        finally
        {
            buffer.Dispose();
        }
    }

    [Fact]
    internal void A_text_that_fits_in_the_initial_memory_is_not_moved_and_disposing_is_harmless()
    {
        Span<char> initial = stackalloc char[16];
        var buffer = new TextBuffer(initial);

        buffer.Append("abc".AsSpan());
        buffer.Append('d');
        var text = buffer.ToString();
        buffer.Dispose();
        buffer.Dispose();

        Assert.Equal("abcd", text);
    }
}
