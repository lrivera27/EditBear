namespace EditBear.Focus;

internal class FocusCommand(FocusUseCase focus)
{
    public int Run(List<string> arguments)
    {
        var terms = arguments[1..];
        var path = ".";
        if (terms is [.., "--root", var folder])
        {
            path = folder;
            terms = terms[..^2];
        }

        var query = ReadTerms(terms);
        if (query == null || query.Names.Count is < 1 or > FocusTerms.MaximumCount
            || query.Names.Any(InvalidTerm) || !Directory.Exists(path))
        {
            Console.Error.WriteLine("Usage: focus Name [more terms] [--root directory]. Use 1 to 8 short literals or pipe a short description to focus --task.");
            return 1;
        }

        try
        {
            var directory = new DirectoryInfo(path);
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                Console.Error.WriteLine("Choose a directory without a link.");
                return 1;
            }

            var result = focus.Execute(directory, query);
            if (result.FirstSkippedFile is { } skipped)
            {
                var others = result.SkippedCount > 1 ? $" and {result.SkippedCount - 1} more" : string.Empty;
                Console.Error.WriteLine($"Unsupported encoding. Skipped '{skipped}'{others}.");
            }

            if (result.Matches.Count == 0)
            {
                Console.Error.WriteLine("No matching source. Try a shorter fragment of an existing name.");
                return 1;
            }

            var shown = new HashSet<string>();
            foreach (var match in result.Matches)
            {
                var context = shown.Add(match.Path) ? match.Context : string.Empty;
                Console.WriteLine($"{match.Path}:{match.FirstLine}{context}");
                Console.WriteLine(match.Text);
            }

            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not read source. {error.Message}");
            return 1;
        }
    }

    private static FocusTerms? ReadTerms(List<string> terms)
    {
        if (terms is ["--task"])
        {
            return Console.IsInputRedirected ? FocusTerms.FromTask(Console.In) : null;
        }

        var names = terms.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new FocusTerms { Names = names };
    }

    private static bool InvalidTerm(string term)
    {
        return string.IsNullOrWhiteSpace(term) || term.Length > FocusTerms.MaximumLength
            || term.StartsWith("--", StringComparison.Ordinal) || term.Any(char.IsControl);
    }
}
