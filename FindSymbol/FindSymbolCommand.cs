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
        var countOnly = arguments.Remove("--count");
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
            Console.Error.WriteLine($"Usage: {command} Name [directory|file.cs|file.vb] [--next Name ...] [--exclude-tests] [--count]");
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
            var request = new FindSymbolRequest
            {
                Command = command,
                Path = path,
                Selectors = selectors,
                References = references,
                CountOnly = countOnly,
                ExcludeTests = excludeTests,
            };
            return Search(request);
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

    private int Search(FindSymbolRequest request)
    {
        var command = request.Command;
        var names = request.Selectors.Where(name => !IsQualified(command, name)).ToList();
        var queries = request.Selectors.Where(name => IsQualified(command, name)).ToList();
        var later = names.Count > 1
            ? names.Skip(1).Distinct().ToDictionary(name => name, _ => new SymbolReport())
            : null;
        var options = new ProjectLoadOptions { ExcludeTests = request.ExcludeTests };
        var load = (ProjectLoadResult?)null;
        var qualified = (List<SymbolLookup>?)null;
        var index = 0;
        var searchedNames = false;
        foreach (var selector in request.Selectors)
        {
            var bound = IsQualified(command, selector);
            if (!bound && searchedNames && later != null)
            {
                later[selector].PrintBuffered(selector);
                continue;
            }

            if (!bound)
            {
                var distinct = names.Distinct().ToList();
                var matches = search.Execute(distinct, request);
                SymbolReport.Print(command, selector, matches, "name candidates", request.CountOnly, later);
                searchedNames = true;
                continue;
            }

            // Qualified lookups share one read-only project for this invocation
            load ??= RefactorProject.Load(request.Path, request.References, options: options);
            if (load.Project is not { } project)
            {
                Console.Error.WriteLine(load.Error);
                return 1;
            }

            qualified ??= resolveSymbol.Execute(queries, project, expandPatterns: request.CountOnly);
            var lookup = qualified[index++];
            var exitCode = ReportQualified(command, selector, lookup, request.CountOnly);
            if (exitCode != 0)
            {
                return exitCode;
            }
        }

        return 0;
    }

    private static IEnumerable<SymbolMatch> Describe(IEnumerable<SyntaxToken> matches, bool countOnly)
    {
        foreach (var token in matches)
        {
            if (token.Parent is not { } node)
            {
                continue;
            }

            var match = CSharpMatches.Describe(token, node, countOnly);
            if (!countOnly)
            {
                match.Path = Path.GetRelativePath(Environment.CurrentDirectory, node.SyntaxTree.FilePath);
            }

            yield return match;
        }
    }

    private static int ReportQualified(
        string command,
        string selector,
        SymbolLookup lookup,
        bool countOnly)
    {
        if (lookup.Error.Length > 0)
        {
            Console.Error.WriteLine(lookup.Error);
            return 1;
        }

        if (command == "callers" && lookup.Matches.Any(item => item.Target is not IMethodSymbol))
        {
            Console.Error.WriteLine("Choose a C# method for callers. Use references for other symbols.");
            return 1;
        }

        var matches = lookup.Matches.SelectMany(item => item.References);
        var descriptions = Describe(matches, countOnly);
        var label = lookup.Matches.Count == 1
            ? "bound references"
            : $"bound references across {lookup.Matches.Count} members";
        SymbolReport.Print(command, selector, descriptions, label, countOnly);

        var incomplete = lookup.Matches.FirstOrDefault(item => item.Incomplete.Length > 0);
        if (incomplete != null)
        {
            Console.Error.WriteLine($"Search incomplete. {incomplete.Incomplete}");
            return 1;
        }

        return 0;
    }
}
