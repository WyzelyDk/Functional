using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Wyzely.Functional;

/// <summary>
/// Describes why an operation failed. An error is immutable: every <c>With...</c> method returns a modified copy.
/// </summary>
/// <remarks>
/// <para>
/// An error carries a human-readable message, an optional stable <see cref="Code"/>, a <see cref="Kind"/>,
/// a <see cref="IsTransient"/> flag for retry decisions, an optional cause (<see cref="Exception"/>),
/// structured <see cref="Details"/> and <see cref="Context"/> frames that tell where the failure travelled through.
/// </para>
/// <para>
/// The message of an error is a template: <c>"Upload to {Path} failed"</c> combined with <c>.WithDetail("Path", path)</c> renders as
/// <c>Upload to a/b.json failed</c>. The template stays available as a stable identity for grouping and logging,
/// and the values stay available as structured data.
/// </para>
/// <para>
/// Several failures are represented by one error as well: <see cref="Aggregate(IEnumerable{Error})"/> returns an error whose
/// <see cref="Children"/> hold the individual errors, so a <see cref="Result"/> only ever has to carry a single error.
/// </para>
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
[JsonConverter(typeof(ErrorJsonGuard))]
public sealed partial class Error : IEquatable<Error>
{
    // The characters on the stack that a message is written into before it moves to a rented array: most messages fit.
    private const int StackBufferLength = 128;

    private static readonly IReadOnlyList<ErrorDetail> NoDetails = new ReadOnlyCollection<ErrorDetail>(Array.Empty<ErrorDetail>());
    private static readonly IReadOnlyList<ErrorFrame> NoContext = new ReadOnlyCollection<ErrorFrame>(Array.Empty<ErrorFrame>());
    private static readonly IReadOnlyList<Error> NoChildren = new ReadOnlyCollection<Error>(Array.Empty<Error>());

    // What only a rich error has. A plain error, which is the one that is created in a hot path, holds no more than a null here.
    private readonly Rich? _rich;

    [SuppressMessage(
        "Sonar",
        "S107",
        Justification = "Every field of this immutable error is set here in one go (one allocation); grouping them would only add an indirection.")]
    private Error(
        string template,
        ErrorKind kind,
        string? code,
        bool isTransient,
        Exception? exception,
        IReadOnlyList<ErrorDetail> details,
        IReadOnlyList<ErrorFrame> context,
        IReadOnlyList<Error> children)
    {
        Template = template;
        Kind = kind;
        Code = code;
        IsTransient = isTransient;
        Exception = exception;

        var isPlain = ReferenceEquals(details, NoDetails) && ReferenceEquals(context, NoContext) && ReferenceEquals(children, NoChildren);
        _rich = isPlain ? null : new Rich(details, context, children);
    }

    // A copy that changes none of what a rich error holds shares it with the original, so it is one object, however rich the original was.
    private Error(string template, ErrorKind kind, string? code, bool isTransient, Exception? exception, Rich? rich)
    {
        Template = template;
        Kind = kind;
        Code = code;
        IsTransient = isTransient;
        Exception = exception;
        _rich = rich;
    }

    /// <summary>Gets the message template of the error, for example <c>Upload to {Path} failed</c>. It is a stable identity for grouping.</summary>
    /// <remarks>For an aggregate error this is a fixed summary text; the individual messages are in <see cref="Children"/>.</remarks>
    public string Template { get; }

    /// <summary>Gets the message of the error with every placeholder replaced by the value of the detail with the same name.</summary>
    /// <remarks>
    /// A placeholder without a matching detail is kept as written. <c>{{</c> and <c>}}</c> produce a single brace.
    /// The context frames are not part of the message; <see cref="ToString"/> includes them.
    /// For an aggregate error the message joins the descriptions of the children with <see cref="ResultOptions.ChildSeparator"/> (<c>, </c> by default).
    /// </remarks>
    public string Message => _rich is null ? Format(Template, NoDetails, redact: false) : _rich.Message ??= BuildMessage(redact: false);

    /// <summary>
    /// Gets the message like <see cref="Message"/>, but with the value of every sensitive detail replaced by
    /// <see cref="ResultOptions.RedactedValue"/> (<c>***</c> by default).
    /// </summary>
    public string RedactedMessage => _rich is null ? Format(Template, NoDetails, redact: true) : _rich.RedactedMessage ??= BuildMessage(redact: true);

    /// <summary>Gets the optional, stable, machine-readable code of the error, or <see langword="null"/>.</summary>
    public string? Code { get; }

    /// <summary>Gets the class of the failure. It is <see cref="ErrorKind.Failure"/> unless a more specific kind was set.</summary>
    public ErrorKind Kind { get; }

    /// <summary>Gets a value indicating whether retrying the operation later might succeed.</summary>
    public bool IsTransient { get; }

    /// <summary>Gets the exception that caused the error, or <see langword="null"/> when there is none.</summary>
    public Exception? Exception { get; }

    /// <summary>Gets the structured details of the error, in the order they were added.</summary>
    public IReadOnlyList<ErrorDetail> Details => _rich?.Details ?? NoDetails;

    /// <summary>Gets the context frames of the error, outermost first.</summary>
    /// <remarks>
    /// A frame is added by <see cref="WithContext(string)"/> each time the error passes a layer that knows more about the situation.
    /// A frame is a message template with details of its own, so a value that a layer adds is structured, and can be redacted, like the details of the error.
    /// </remarks>
    public IReadOnlyList<ErrorFrame> Context => _rich?.Context ?? NoContext;

    /// <summary>Gets the individual errors of an aggregate error. It is empty for an error that is not an aggregate.</summary>
    public IReadOnlyList<Error> Children => _rich?.Children ?? NoChildren;

    /// <summary>Gets a value indicating whether this error combines several individual errors.</summary>
    public bool IsAggregate => _rich is not null && _rich.Children.Count > 0;

    private sealed class Rich(IReadOnlyList<ErrorDetail> details, IReadOnlyList<ErrorFrame> context, IReadOnlyList<Error> children)
    {
        internal IReadOnlyList<ErrorDetail> Details { get; } = details;

        internal IReadOnlyList<ErrorFrame> Context { get; } = context;

        internal IReadOnlyList<Error> Children { get; } = children;

        internal string? Message { get; set; }

        internal string? RedactedMessage { get; set; }
    }
}
