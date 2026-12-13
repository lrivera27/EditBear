using System.Text.RegularExpressions;
using EditBear.FileEdits;

namespace EditBear.FindSymbol;

internal class FindSymbolCommand
{
    public int Run(List<string> arguments)
    {
        if (arguments.Count is < 2 or > 3 || !Regex.IsMatch(arguments[1], @"\A[\p{L}_]\w*\z"))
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

        var search = new FindSymbolUseCase();
        var previousPath = string.Empty;
        var count = 0;
        try
        {
            foreach (var match in search.Execute(arguments[1], path))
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
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Search incomplete. {error.Message}");
            return 1;
        }

        Console.WriteLine($"{arguments[1]} name candidates: {count}");
        return 0;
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
