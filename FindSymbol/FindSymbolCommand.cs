using System.Text.RegularExpressions;
using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;

namespace EditBear.FindSymbol;

internal class FindSymbolCommand(FindSymbolUseCase search, ResolveSymbolUseCase resolveSymbol)
{
    public int Run(List<string> arguments, List<string> references)
    {
        var command = arguments[0];
        var excludeTests = arguments.Remove("--exclude-tests");
        var hasPath = arguments is [_, _, not "--next", ..];
        var path = hasPath ? arguments[2] : ".";
        var selectors = ReadSelectors(arguments, hasPath);
        if (arguments[^1] == "--next")
        {
            Console.Error.WriteLine("Add a selector after --next, for example --next Save.");
            return 1;
        }

        if (selectors.Count == 0)
        {
            Console.Error.WriteLine($"Usage: {command} Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests]");
            return 1;
        }

        foreach (var selector in selectors)
        {
            if (IsQualified(command, selector) || Regex.IsMatch(selector, @"\A[\p{L}_]\w*\z"))
            {
                continue;
            }

            var hint = command is "references" or "callers"
                ? "Use a bare name like Load or include the C# type before a signature, for example 'Store.Load(int)'."
                : $"Use a bare name with {command}, for example {command} Load. Use references or callers for 'Store.Load(int)'.";
            Console.Error.WriteLine(hint);
            return 1;
        }

        if (!Directory.Exists(path) && (!File.Exists(path) || !SourceFiles.IsSource(path)))
        {
            Console.Error.WriteLine($"Choose an existing directory or .cs or .vb file. Received '{path}'.");
            return 1;
        }

        try
        {
            return Search(command, path, selectors, references, excludeTests);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Search incomplete. {error.Message}");
            return 1;
        }
    }

    public static FindSymbolCommand Create()
    {
        var search = new FindSymbolUseCase();
        var resolveSymbol = new ResolveSymbolUseCase();
        return new FindSymbolCommand(search, resolveSymbol);
    }

    private static List<string> ReadSelectors(List<string> arguments, bool hasPath)
    {
        if (arguments.Count < 2)
        {
            return [];
        }

        var selectors = new List<string> { arguments[1] };
        var firstSeparator = hasPath ? 3 : 2;
        for (var index = firstSeparator; index < arguments.Count; index += 2)
        {
            if (arguments[index] != "--next" || index + 1 == arguments.Count)
            {
                return [];
            }

            selectors.Add(arguments[index + 1]);
        }

        return selectors;
    }

    private static bool IsQualified(string command, string selector)
    {
        return command is "callers" or "references" && selector.Contains('.');
    }

    private int Search(
        string command,
        string path,
        List<string> selectors,
        List<string> references,
        bool excludeTests)
    {
        Dictionary<string, SymbolReport>? later = null;
        var load = (ProjectLoadResult?)null;
        foreach (var selector in selectors)
        {
            if (!IsQualified(command, selector))
            {
                if (later != null)
                {
                    later[selector].PrintBuffered(selector);
                    continue;
                }

                var names = selectors.Count == 1 ? selectors : selectors.Where(name => !IsQualified(command, name)).ToList();
                if (names.Count > 1)
                {
                    later = names.Skip(1).Distinct().ToDictionary(name => name, _ => new SymbolReport());
                    names = names.Distinct().ToList();
                }

                var matches = search.Execute(names, path, excludeTests);
                SymbolReport.Print(command, selector, matches, "name candidates", later);
                continue;
            }

            // Qualified lookups share one read-only project for this invocation
            load ??= RefactorProject.Load(path, references, excludeTests: excludeTests);
            if (load.Project is not { } project)
            {
                Console.Error.WriteLine(load.Error);
                return 1;
            }

            var exitCode = ReportQualified(command, selector, project);
            if (exitCode != 0)
            {
                return exitCode;
            }
        }

        return 0;
    }

    private int ReportQualified(string command, string selector, RefactorProject project)
    {
        var lookup = resolveSymbol.Execute(selector, project);
        if (lookup.Resolution is not { } resolved)
        {
            Console.Error.WriteLine(lookup.Error);
            return 1;
        }

        if (command == "callers" && resolved.Target is not IMethodSymbol)
        {
            Console.Error.WriteLine("Choose a C# method for callers. Use references for other symbols.");
            return 1;
        }

        var matches = resolved.References.Select(token =>
        {
            var match = CSharpMatches.Describe(token);
            match.Path = Path.GetRelativePath(Environment.CurrentDirectory, token.SyntaxTree!.FilePath);
            return match;
        });
        SymbolReport.Print(command, selector, matches, "bound references");
        if (resolved.Incomplete.Length > 0)
        {
            Console.Error.WriteLine($"Search incomplete. {resolved.Incomplete}");
            return 1;
        }

        return 0;
    }
}
