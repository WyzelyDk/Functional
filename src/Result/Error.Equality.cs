namespace Wyzely.Functional;

/// <content>
/// Structural equality: two errors are equal when everything that describes them is equal.
/// </content>
public sealed partial class Error
{
    /// <summary>Determines whether two errors are equal.</summary>
    /// <param name="left">The first error.</param>
    /// <param name="right">The second error.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or structurally equal.</returns>
    public static bool operator ==(Error? left, Error? right) => left is null ? right is null : left.Equals(right);

    /// <summary>Determines whether two errors are different.</summary>
    /// <param name="left">The first error.</param>
    /// <param name="right">The second error.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they differ structurally.</returns>
    public static bool operator !=(Error? left, Error? right) => !(left == right);

    /// <summary>Determines whether another error is structurally equal to this one.</summary>
    /// <param name="other">The error to compare with.</param>
    /// <returns>
    /// <see langword="true"/> when template, code, kind, transient flag, details, context and children are equal and both errors
    /// refer to the same <see cref="Exception"/> instance.
    /// </returns>
    public bool Equals(Error? other)
    {
        if (other is null)
        {
            return false;
        }

        return ReferenceEquals(this, other) || (SameScalars(other) && SameCollections(other));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as Error);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var templateHash = StringComparer.Ordinal.GetHashCode(Template);
        var codeHash = Code is null ? 0 : StringComparer.Ordinal.GetHashCode(Code);
        var kindHash = Kind.GetHashCode();

        return HashCodeHelper.Combine(templateHash, codeHash, kindHash, Children.Count);
    }

    private static bool SameItems<TItem>(IReadOnlyList<TItem> left, IReadOnlyList<TItem> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!EqualityComparer<TItem>.Default.Equals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    private bool SameScalars(Error other) =>
        string.Equals(Template, other.Template, StringComparison.Ordinal)
        && string.Equals(Code, other.Code, StringComparison.Ordinal)
        && Kind.Equals(other.Kind)
        && IsTransient == other.IsTransient
        && ReferenceEquals(Exception, other.Exception);

    // Two plain errors, and a copy that shares what its original holds, have nothing to compare.
    private bool SameCollections(Error other) =>
        ReferenceEquals(_rich, other._rich)
        || (SameItems(Details, other.Details) && SameItems(Context, other.Context) && SameItems(Children, other.Children));
}
