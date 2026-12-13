namespace EditBear.FindSymbol;

internal class SymbolReport
{
    private const int MinimumGroupSize = 3;
    private const int MaximumGroupSize = 64;

    private readonly OrderedDictionary<string, List<int>> _locations = new(StringComparer.Ordinal);
    private string _previousPath = string.Empty;
    private string _member = string.Empty;
    private MatchKind _kind;
    private int _pending;

    public static void Print(string command, string selector, IEnumerable<SymbolMatch> matches, string label)
    {
        var report = new SymbolReport();
        var count = 0;
        try
        {
            foreach (var match in matches)
            {
                if (!Includes(command, match.Kind))
                {
                    continue;
                }

                report.Add(match, command);
                count++;
            }
        }
        finally
        {
            // Preserve earlier hits if a later file cannot be read
            report.Flush();
        }

        Console.WriteLine($"{selector} {label}: {count}");
    }

    private void Add(SymbolMatch match, string command)
    {
        if (_kind != match.Kind || _member != match.Member || _pending == MaximumGroupSize)
        {
            Flush();
        }

        _kind = match.Kind;
        _member = match.Member;
        var number = match.Line.LineNumber + 1;
        if (command == "callers")
        {
            var example = CallLine(match);
            var line = number.ToString();
            PrintLocation(match.Path, line, example);
            return;
        }

        // Keep only paths and line numbers. A TextLine holds the entire source
        if (!_locations.TryGetValue(match.Path, out var lines))
        {
            lines = [];
            _locations.Add(match.Path, lines);
        }

        lines.Add(number);
        _pending++;
    }

    private void Flush()
    {
        if (_pending == 0)
        {
            return;
        }

        if (_pending < MinimumGroupSize)
        {
            PrintIndividualHits();
        }
        else if (_locations.Count == 1)
        {
            var file = _locations.GetAt(0);
            var lines = string.Join(",", file.Value);
            PrintLocation(file.Key, lines);
        }
        else
        {
            PrintFiles();
        }

        _locations.Clear();
        _pending = 0;
    }

    private void PrintIndividualHits()
    {
        foreach (var file in _locations)
        {
            foreach (var number in file.Value)
            {
                var line = number.ToString();
                PrintLocation(file.Key, line);
            }
        }
    }

    private void PrintFiles()
    {
        Console.WriteLine($"{_kind}{Context}");
        foreach (var file in _locations)
        {
            var lines = string.Join(",", file.Value);
            Console.WriteLine($" {file.Key}:{lines}");
            _previousPath = file.Key;
        }
    }

    private string Context => _member.Length == 0 ? string.Empty : $" in {_member}";

    private void PrintLocation(string path, string lines, string example = "")
    {
        var location = path == _previousPath ? $"  {_kind} " : $"{_kind} {path}:";
        Console.WriteLine($"{location}{lines}{Context}{example}");
        _previousPath = path;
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
