namespace EditBear.FindSymbol;

internal class SymbolReport
{
    private const int MinimumGroupSize = 3;
    private const int MaximumGroupSize = 64;

    private readonly TextWriter _output;
    private readonly OrderedDictionary<string, List<int>> _locations = new(StringComparer.Ordinal);
    private string _previousPath = string.Empty;
    private string _previousExample = string.Empty;
    private string _member = string.Empty;
    private MatchKind _kind;
    private int _pending;
    private int _count;

    public SymbolReport()
        : this(new StringWriter())
    {
    }

    private SymbolReport(TextWriter output)
    {
        _output = output;
    }

    public static void Print(
        string command,
        string selector,
        IEnumerable<SymbolMatch> matches,
        string label,
        bool countOnly,
        Dictionary<string, SymbolReport>? later = null)
    {
        var report = new SymbolReport(Console.Out);
        try
        {
            foreach (var match in matches)
            {
                if (!Includes(command, match.Kind))
                {
                    continue;
                }

                // Stream the first selector. Keep only formatted output for later names, never source trees
                if (later != null && later.TryGetValue(match.Name, out var buffered))
                {
                    buffered.Add(match, command, countOnly);
                }

                if (later == null || match.Name == selector)
                {
                    report.Add(match, command, countOnly);
                }
            }
        }
        finally
        {
            // Preserve earlier hits if a later file cannot be read
            report.Flush();
        }

        Console.WriteLine($"{selector} {label}: {report._count}");
    }

    public void PrintBuffered(string selector)
    {
        Flush();
        var text = _output.ToString();
        Console.Write(text);
        Console.WriteLine($"{selector} name candidates: {_count}");
    }

    private void Add(SymbolMatch match, string command, bool countOnly)
    {
        _count++;
        if (countOnly)
        {
            return;
        }

        if (_kind != match.Kind || _member != match.Member || _pending == MaximumGroupSize)
        {
            Flush();
            _previousExample = string.Empty;
        }

        _kind = match.Kind;
        _member = match.Member;
        var number = match.Line.LineNumber + 1;
        if (command == "callers")
        {
            var example = CallLine(match);
            var line = number.ToString();
            var repeated = match.Path == _previousPath && example == _previousExample;
            PrintLocation(match.Path, line, repeated ? string.Empty : example);
            _previousExample = example;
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
        _output.WriteLine($"{_kind}{Context}");
        foreach (var file in _locations)
        {
            var lines = string.Join(",", file.Value);
            _output.WriteLine($" {file.Key}:{lines}");
            _previousPath = file.Key;
        }
    }

    private string Context => _member.Length == 0 ? string.Empty : $" in {_member}";

    private void PrintLocation(string path, string lines, string example = "")
    {
        var location = path == _previousPath ? $"  {_kind} " : $"{_kind} {path}:";
        _output.WriteLine($"{location}{lines}{Context}{example}");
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
