using System.Collections.ObjectModel;

namespace Wyzely.Functional;

/// <content>
/// Combining several errors into one, so that a result only ever carries a single error.
/// </content>
public sealed partial class Error
{
    /// <summary>Combines several errors into one error whose <see cref="Children"/> are the individual errors.</summary>
    /// <param name="errors">The errors to combine. Nested aggregates are flattened.</param>
    /// <returns>
    /// The only error when exactly one individual error remains after flattening, otherwise an aggregate error.
    /// The kind of an aggregate is the kind its children share, or <see cref="ErrorKind.Failure"/> when they differ; it is transient when every child is.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="errors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty or contains <see langword="null"/>.</exception>
    public static Error Aggregate(IEnumerable<Error> errors)
    {
        Guard.NotNull(errors, nameof(errors));
        Error? only = null;
        List<Error>? leaves = null;

        foreach (var error in errors)
        {
            if (error is null)
            {
                throw new ArgumentException("The errors cannot contain null.", nameof(errors));
            }

            if (error.IsAggregate)
            {
                foreach (var child in error.Children)
                {
                    Collect(child, ref only, ref leaves);
                }
            }
            else
            {
                Collect(error, ref only, ref leaves);
            }
        }

        if (leaves is not null)
        {
            return CreateAggregate(leaves);
        }

        return only ?? throw new ArgumentException("At least one error is required.", nameof(errors));
    }

    /// <summary>Returns the individual errors: the children of an aggregate error, or the error itself.</summary>
    /// <returns>A list with at least one error.</returns>
    public IReadOnlyList<Error> Flatten() => IsAggregate ? Children : new ReadOnlyCollection<Error>([this]);

    /// <summary>
    /// Keeps the first error in a variable of its own, and creates the list only when a second one arrives,
    /// so that a single failure among many results costs no list.
    /// </summary>
    /// <param name="error">The error to collect.</param>
    /// <param name="first">The first error that was collected, or <see langword="null"/> when none was.</param>
    /// <param name="errors">The list of all errors once there are two or more, otherwise <see langword="null"/>.</param>
    internal static void Collect(Error error, ref Error? first, ref List<Error>? errors)
    {
        if (errors is not null)
        {
            errors.Add(error);
        }
        else if (first is null)
        {
            first = error;
        }
        else
        {
            errors = [first, error];
        }
    }

    /// <summary>Does what <see cref="Aggregate(IEnumerable{Error})"/> does for a single error, without a list when the error is not an aggregate.</summary>
    /// <param name="error">The only error.</param>
    /// <returns>The error itself, or for an aggregate error a new aggregate of its children.</returns>
    internal static Error AggregateSingle(Error error)
    {
        if (!error.IsAggregate)
        {
            return error;
        }

        var leaves = new List<Error>(error.Children);

        return CreateAggregate(leaves);
    }

    private static Error CreateAggregate(List<Error> leaves)
    {
        var kind = leaves[0].Kind;
        var isTransient = true;
        var sharesKind = true;

        foreach (var leaf in leaves)
        {
            sharesKind &= leaf.Kind.Equals(kind);
            isTransient &= leaf.IsTransient;
        }

        var children = new ReadOnlyCollection<Error>(leaves);

        return new Error(
            ResultConfiguration.Current.AggregateMessage,
            sharesKind ? kind : default,
            null,
            isTransient,
            null,
            NoDetails,
            NoContext,
            children);
    }
}
