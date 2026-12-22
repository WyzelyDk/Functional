using System.Buffers;

namespace Wyzely.Functional.Internal;

/// <summary>
/// Builds a text in a buffer on the stack and moves to a rented array only when the text outgrows it, so that rendering a message
/// allocates the finished string and nothing else. It must be disposed, which returns a rented array.
/// </summary>
internal ref struct TextBuffer
{
    private Span<char> _chars;
    private char[]? _rented;
    private int _length;

    /// <summary>Initializes a new instance of the <see cref="TextBuffer"/> struct.</summary>
    /// <param name="initial">The memory to start with, usually on the stack.</param>
    internal TextBuffer(Span<char> initial)
    {
        _chars = initial;
        _rented = null;
        _length = 0;
    }

    /// <summary>Creates the string that holds what was appended.</summary>
    /// <returns>The text.</returns>
    public override readonly string ToString() => new(_chars[.._length]);

    /// <summary>Appends a character.</summary>
    /// <param name="value">The character to append.</param>
    internal void Append(char value)
    {
        if (_length == _chars.Length)
        {
            Grow(1);
        }

        _chars[_length] = value;
        _length++;
    }

    /// <summary>Appends a text.</summary>
    /// <param name="value">The characters to append.</param>
    internal void Append(ReadOnlySpan<char> value)
    {
        if (value.Length > _chars.Length - _length)
        {
            Grow(value.Length);
        }

        value.CopyTo(_chars[_length..]);
        _length += value.Length;
    }

    /// <summary>Returns the rented array, if there is one. The buffer cannot be used afterwards.</summary>
    internal void Dispose()
    {
        var rented = _rented;
        this = default;

        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }
    }

    private void Grow(int additional)
    {
        var size = Math.Max(_chars.Length * 2, _length + additional);
        var next = ArrayPool<char>.Shared.Rent(size);
        var previous = _rented;
        _chars[.._length].CopyTo(next);
        _chars = next;
        _rented = next;

        if (previous is not null)
        {
            ArrayPool<char>.Shared.Return(previous);
        }
    }
}
