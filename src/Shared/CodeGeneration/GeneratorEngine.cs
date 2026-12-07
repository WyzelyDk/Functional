using System.Text;

namespace Wyzely.Functional.CodeGeneration;

/// <summary>Generates the files of an operation catalog for one library and saves them in the repository.</summary>
/// <param name="profile">What differs between the libraries that share this engine.</param>
/// <param name="operations">The operation catalog of the library.</param>
internal sealed class GeneratorEngine(GeneratorProfile profile, IReadOnlyList<OperationSpec> operations)
{
    /// <summary>The name of the solution file that marks the repository root.</summary>
    internal const string SolutionFileName = "Wyzely.Functional.slnx";

    /// <summary>Finds the repository root: the closest directory, starting here and going up, that contains the solution file.</summary>
    /// <param name="start">The directory to start from.</param>
    /// <returns>The repository root, or <see langword="null"/> when no solution file was found.</returns>
    internal static string? FindRoot(string start)
    {
        var directory = new DirectoryInfo(start);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>
    /// Runs the tool: finds the repository root, generates the files and replaces the generated files in the repository.
    /// <c>--stubs</c> writes method bodies that do nothing useful, to see the generated tests fail first.
    /// </summary>
    /// <param name="args">The arguments of the command line.</param>
    /// <param name="currentDirectory">The directory to look for the repository root from first.</param>
    /// <param name="baseDirectory">The directory of the tool, to look from when the current directory is not inside the repository.</param>
    /// <param name="output">Where the summary is written.</param>
    /// <param name="error">Where the error is written when the repository root is not found.</param>
    /// <returns>0 when the files were written, 1 when the repository root was not found.</returns>
    internal async Task<int> RunAsync(string[] args, string currentDirectory, string baseDirectory, TextWriter output, TextWriter error)
    {
        var stubs = args.Contains("--stubs", StringComparer.Ordinal);
        var root = FindRoot(currentDirectory) ?? FindRoot(baseDirectory);

        if (root is null)
        {
            await error.WriteLineAsync($"Could not find {SolutionFileName} above the current directory.");

            return 1;
        }

        var files = Generate(stubs);
        Write(root, files);
        await output.WriteLineAsync($"Generated {files.Count} files{(stubs ? " (stubs)" : string.Empty)} in {root}.");

        return 0;
    }

    /// <summary>Generates every file. The keys are paths relative to the repository root, with forward slashes.</summary>
    /// <param name="stubs"><see langword="true"/> to emit method bodies that do nothing useful (only for the red phase of test-driven work).</param>
    /// <returns>The generated files by relative path.</returns>
    internal IReadOnlyDictionary<string, string> Generate(bool stubs)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var libraryEmitter = new LibraryEmitter(profile);
        var testEmitter = new TestEmitter(profile);

        foreach (var operation in operations)
        {
            foreach (var variant in operation.GetVariants())
            {
                var delegatePart = operation.Delegates.Length == 0 ? string.Empty : $".{FilePart(variant.Delegate)}";
                var secondPart = operation.HasIndependentDelegate ? $".{FilePart(variant.Second)}" : string.Empty;
                var fileName = $"{operation.Stem}.{FilePart(variant.Receiver)}{delegatePart}{secondPart}.g.cs";
                files[$"{profile.LibraryDirectory}/{operation.Name}/{fileName}"] = libraryEmitter.Emit(operation, variant, stubs);
            }

            files[$"{profile.TestDirectory}/{operation.Stem}MatrixTests.g.cs"] = testEmitter.Emit(operation);
        }

        if (profile.ConditionalFactories)
        {
            foreach (var (path, content) in new ConditionalFactoryEmitter(profile).Generate(stubs).Concat(new NotNullFactoryEmitter(profile).Generate(stubs)))
            {
                files[path] = content;
            }
        }

        if (profile.Zip is { } zipKind)
        {
            AddZip(files, zipKind, stubs);
        }

        return files;
    }

    private void AddZip(SortedDictionary<string, string> files, ZipKind zipKind, bool stubs)
    {
        var zip = new ZipEmitter(profile, zipKind);

        for (var arity = 2; arity <= GeneratorSettings.MaxZipArity; arity++)
        {
            files[zip.LibraryPath(arity, selector: false)] = zip.EmitLibrary(arity, selector: false, stubs);
            files[zip.LibraryPath(arity, selector: true)] = zip.EmitLibrary(arity, selector: true, stubs);

            if (zipKind == ZipKind.Maybe)
            {
                files[zip.LibraryPath(arity, selector: true, nullableStruct: true)] = zip.EmitLibrary(arity, selector: true, stubs, nullableStruct: true);
            }

            files[zip.TestPath(arity)] = zip.EmitTests(arity);
        }
    }

    /// <summary>Replaces the generated files in the repository with the given ones. Files are written with CRLF line endings.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="files">The files to write, by relative path.</param>
    internal void Write(string root, IReadOnlyDictionary<string, string> files)
    {
        foreach (var directory in new[] { profile.LibraryDirectory, profile.TestDirectory })
        {
            var path = Path.Combine(root, directory);
            Directory.CreateDirectory(path);

            foreach (var stale in Directory.GetFiles(path, "*.g.cs", SearchOption.AllDirectories))
            {
                File.Delete(stale);
            }

            foreach (var empty in Directory.GetDirectories(path).Where(subdirectory => Directory.GetFileSystemEntries(subdirectory).Length == 0))
            {
                Directory.Delete(empty);
            }
        }

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        foreach (var (relativePath, content) in files)
        {
            var file = Path.Combine(root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content.Replace("\n", "\r\n"), encoding);
        }
    }

    // The part of a file name that says how a receiver or delegate is wrapped: Sync, Task or ValueTask.
    private static string FilePart(Wrapper wrapper) => wrapper == Wrapper.None ? "Sync" : wrapper.ToString();
}
