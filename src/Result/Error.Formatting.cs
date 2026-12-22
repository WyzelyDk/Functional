namespace Wyzely.Functional;

/// <content>
/// The text of an error: rendering the message template with its details, and the full description with the context frames.
/// </content>
public sealed partial class Error
{
    /// <summary>Returns the message prefixed with the context frames, outermost first, for example <c>Import: Checkout: Upload failed.</c>.</summary>
    /// <returns>The full description of the error, including sensitive details.</returns>
    public override string ToString() => Describe(redact: false);

    /// <summary>Returns the same text as <see cref="ToString"/> but with sensitive details replaced by <see cref="ResultOptions.RedactedValue"/>.</summary>
    /// <returns>The full description of the error that is safe to log.</returns>
    public string ToRedactedString() => Describe(redact: true);

    /// <summary>Renders a message template with its details.</summary>
    /// <param name="template">The template, whose <c>{Name}</c> placeholders are replaced.</param>
    /// <param name="details">The details whose names the placeholders refer to.</param>
    /// <param name="redact"><see langword="true"/> to replace the value of a sensitive detail.</param>
    /// <returns>The rendered text.</returns>
    internal static string Format(string template, IReadOnlyList<ErrorDetail> details, bool redact)
    {
        if (template.IndexOf('{') < 0 && template.IndexOf('}') < 0)
        {
            return template;
        }

        Span<char> initial = stackalloc char[StackBufferLength];
        var buffer = new TextBuffer(initial);

        try
        {
            var position = 0;

            while (position < template.Length)
            {
                var remaining = template.AsSpan(position);
                var brace = remaining.IndexOfAny('{', '}');

                if (brace < 0)
                {
                    buffer.Append(remaining);
                    break;
                }

                var text = remaining[..brace];
                buffer.Append(text);
                position = AppendBrace(ref buffer, template, position + brace, details, redact);
            }

            return buffer.ToString();
        }
        finally
        {
            buffer.Dispose();
        }
    }

    // The position is at a brace: a doubled one stands for itself, a single opening one starts a placeholder, a single closing one is text.
    private static int AppendBrace(ref TextBuffer buffer, string template, int position, IReadOnlyList<ErrorDetail> details, bool redact)
    {
        var current = template[position];

        if (IsEscapedBrace(template, position))
        {
            buffer.Append(current);

            return position + 2;
        }

        if (current == '{')
        {
            return AppendPlaceholder(ref buffer, template, position, details, redact);
        }

        buffer.Append(current);

        return position + 1;
    }

    private static bool IsEscapedBrace(string template, int position) =>
        (template[position] == '{' || template[position] == '}')
        && position + 1 < template.Length
        && template[position + 1] == template[position];

    private static int AppendPlaceholder(ref TextBuffer buffer, string template, int start, IReadOnlyList<ErrorDetail> details, bool redact)
    {
        var end = template.IndexOf('}', start + 1);

        if (end < 0)
        {
            var rest = template.AsSpan(start);
            buffer.Append(rest);

            return template.Length;
        }

        var name = template.AsSpan(start + 1, end - start - 1);
        var found = false;

        for (var index = 0; index < details.Count && !found; index++)
        {
            if (name.Equals(details[index].Name, StringComparison.Ordinal))
            {
                var rendered = details[index].Render(redact);
                buffer.Append(rendered);
                found = true;
            }
        }

        if (!found)
        {
            var placeholder = template.AsSpan(start, end - start + 1);
            buffer.Append(placeholder);
        }

        return end + 1;
    }

    // The messages are written into a buffer on the stack, so that a message costs the finished string and nothing else.
    // There are no lambdas here either: they would capture redact, and a closure is built when the method that holds them is entered.
    private string BuildMessage(bool redact) => IsAggregate ? BuildAggregateMessage(redact) : Format(Template, Details, redact);

    private string BuildAggregateMessage(bool redact)
    {
        var separator = ResultConfiguration.Current.ChildSeparator;
        var children = Children;
        Span<char> initial = stackalloc char[StackBufferLength];
        var buffer = new TextBuffer(initial);

        try
        {
            for (var index = 0; index < children.Count; index++)
            {
                if (index > 0)
                {
                    buffer.Append(separator);
                }

                var description = children[index].Describe(redact);
                buffer.Append(description);
            }

            return buffer.ToString();
        }
        finally
        {
            buffer.Dispose();
        }
    }

    private string Describe(bool redact)
    {
        var message = redact ? RedactedMessage : Message;

        return Context.Count == 0 ? message : DescribeWithContext(message, redact);
    }

    private string DescribeWithContext(string message, bool redact)
    {
        var separator = ResultConfiguration.Current.ContextSeparator;
        var frames = Context;
        Span<char> initial = stackalloc char[StackBufferLength];
        var buffer = new TextBuffer(initial);

        try
        {
            for (var index = 0; index < frames.Count; index++)
            {
                var frameMessage = redact ? frames[index].RedactedMessage : frames[index].Message;
                buffer.Append(frameMessage);
                buffer.Append(separator);
            }

            buffer.Append(message);

            return buffer.ToString();
        }
        finally
        {
            buffer.Dispose();
        }
    }
}
