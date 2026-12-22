namespace Wyzely.Functional.Internal;

/// <summary>
/// Builds the failed result that the generated <c>Zip</c> methods return: the error of the one result that failed, or an aggregate of all the errors.
/// </summary>
internal static class ZipFailure
{
    /// <summary>Creates a failed result from the errors of the results that were zipped.</summary>
    /// <typeparam name="T">The type of the value of the failed result.</typeparam>
    /// <param name="errors">
    /// The error of each result in argument order, with <see langword="null"/> for the ones that succeeded. At least one must be an error.
    /// </param>
    /// <returns>A failed result with the single error, or with an aggregate of every error in argument order.</returns>
    internal static Result<T> Of<T>(params ReadOnlySpan<Error?> errors)
    {
        Error? first = null;
        List<Error>? failures = null;

        foreach (var error in errors)
        {
            if (error is not null)
            {
                Error.Collect(error, ref first, ref failures);
            }
        }

        // With a single failure there is no list, and the error is the error of the zipped result as it is.
        var combined = failures is null ? first : Error.Aggregate(failures);

        return Result<T>.Failed(combined!);
    }
}
