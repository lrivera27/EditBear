using System.Text.RegularExpressions;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;

namespace EditBear.FindSymbol;

internal class FindSymbolCommand(FindSymbolUseCase search, ResolveSymbolUseCase resolveSymbol)
{
    public int Run(List<string> arguments, List<string> references)
    {
        var qualified = arguments is ["callers" or "references", var selector, ..] && selector.Contains('.');
        if (arguments.Count is < 2 or > 3 || !qualified && !Regex.IsMatch(arguments[1], @"\A[\p{L}_]\w*\z"))
        {
            Console.Error.WriteLine($"Usage: {arguments[0]} Name [directory|file.cs|file.vb]");
            return 1;
        }

        var path = arguments.Count == 3 ? arguments[2] : ".";
        if (!Directory.Exists(path) && (!File.Exists(path) || !SourceFiles.IsSource(path)))
        {
            Console.Error.WriteLine($"Choose an existing directory or .cs or .vb file. Received '{path}'.");
            return 1;
        }

        if (qualified)
        {
            return ReportQualified(arguments, path, references);
        }

        try
        {
            var matches = search.Execute(arguments[1], path);
            Report(arguments, matches, "name candidates");
            return 0;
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

    private int ReportQualified(List<string> arguments, string path, List<string> references)
    {
        var lookup = resolveSymbol.Execute(arguments[1], path, references);
        if (lookup.Resolution is not { } resolved)
        {
            Console.Error.WriteLine(lookup.Error);
            return 1;
        }

        if (arguments[0] == "callers" && resolved.Target is not IMethodSymbol)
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
        Report(arguments, matches, "bound references");
        if (resolved.Incomplete.Length > 0)
        {
            Console.Error.WriteLine($"Search incomplete. {resolved.Incomplete}");
            return 1;
        }

        return 0;
    }

    private static void Report(List<string> arguments, IEnumerable<SymbolMatch> matches, string label)
    {
        var previousPath = string.Empty;
        var count = 0;
        foreach (var match in matches)
        {
            if (!Includes(arguments[0], match.Kind))
            {
                continue;
            }

            var context = match.Member.Length == 0 ? string.Empty : $" in {match.Member}";
            var example = arguments[0] == "callers" ? CallLine(match) : string.Empty;
            var location = match.Path == previousPath ? $"  {match.Kind} " : $"{match.Kind} {match.Path}:";
            Console.WriteLine($"{location}{match.Line.LineNumber + 1}{context}{example}");
            previousPath = match.Path;
            count++;
        }

        Console.WriteLine($"{arguments[1]} {label}: {count}");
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
