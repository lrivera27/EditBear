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
        var hasPath = arguments is [_, _, not "--next", ..];
        var path = hasPath ? arguments[2] : ".";
        var selectors = ReadSelectors(arguments, hasPath);
        if (selectors.Count == 0)
        {
            Console.Error.WriteLine($"Usage: {command} Name [directory|file.cs|file.vb] [--next Name ...]");
            return 1;
        }

        if (!Directory.Exists(path) && (!File.Exists(path) || !SourceFiles.IsSource(path)))
        {
            Console.Error.WriteLine($"Choose an existing directory or .cs or .vb file. Received '{path}'.");
            return 1;
        }

        try
        {
            return Search(command, path, selectors, references);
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

        foreach (var selector in selectors)
        {
            if (!IsQualified(arguments[0], selector) && !Regex.IsMatch(selector, @"\A[\p{L}_]\w*\z"))
            {
                return [];
            }
        }

        return selectors;
    }

    private static bool IsQualified(string command, string selector)
    {
        return command is "callers" or "references" && selector.Contains('.');
    }

    private int Search(string command, string path, List<string> selectors, List<string> references)
    {
        var load = (ProjectLoadResult?)null;
        foreach (var selector in selectors)
        {
            if (!IsQualified(command, selector))
            {
                var matches = search.Execute(selector, path);
                Report(command, selector, matches, "name candidates");
                continue;
            }

            // Qualified lookups share one read-only project for this invocation
            load ??= RefactorProject.Load(path, references);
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
        Report(command, selector, matches, "bound references");
        if (resolved.Incomplete.Length > 0)
        {
            Console.Error.WriteLine($"Search incomplete. {resolved.Incomplete}");
            return 1;
        }

        return 0;
    }

    private static void Report(string command, string selector, IEnumerable<SymbolMatch> matches, string label)
    {
        var previousPath = string.Empty;
        var count = 0;
        foreach (var match in matches)
        {
            if (!Includes(command, match.Kind))
            {
                continue;
            }

            var context = match.Member.Length == 0 ? string.Empty : $" in {match.Member}";
            var example = command == "callers" ? CallLine(match) : string.Empty;
            var location = match.Path == previousPath ? $"  {match.Kind} " : $"{match.Kind} {match.Path}:";
            Console.WriteLine($"{location}{match.Line.LineNumber + 1}{context}{example}");
            previousPath = match.Path;
            count++;
        }

        Console.WriteLine($"{selector} {label}: {count}");
    }

    private static bool Includes(string command, MatchKind kind)
    {
        return command switch
        {
            "definitions" => kind == MatchKind.Definition,
            "references" => kind != MatchKind.Definition,
            "callers" => kind == MatchKind.Call,
            _ => true,
        };
    }

    private static string CallLine(SymbolMatch match)
    {
        const int maxLineLength = 100;
        if (match.Line.Span.Length > maxLineLength)
        {
            return string.Empty;
        }

        var text = match.Line.ToString().Trim();
        if (text.Contains('"') || text.Contains('\'') || text.Contains("//") || text.Contains("/*") || text.Contains("*/"))
        {
            return string.Empty;
        }

        return $"  {text}";
    }
}
