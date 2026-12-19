using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.InspectSource;

internal class InspectSourceUseCase
{
    public SourceEditContent Execute(
        string path,
        List<string?> selectors,
        string? around = null,
        bool comments = false)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".cs" or ".vb"))
        {
            return new SourceEditContent { Error = "Choose a .cs or .vb source file." };
        }

        if (around != null && (string.IsNullOrWhiteSpace(around) || around.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0))
        {
            return new SourceEditContent { Error = "Use one nonblank line of text with --around." };
        }

        try
        {
            var bytes = File.ReadAllBytes(path);
            var source = FileContent.Decode(bytes);
            if (!comments && around == null && selectors is ["--overloads", string method])
            {
                return OverloadInspection.Inspect(source, method, extension == ".vb");
            }

            if (!comments && around == null && selectors is [string pattern] && !pattern.Contains('(')
                && (pattern.Contains('*') || pattern.Contains('?')))
            {
                return OverloadInspection.Inspect(source, pattern, extension == ".vb");
            }

            if (selectors.Contains("--overloads"))
            {
                return new SourceEditContent { Error = OverloadInspection.Usage };
            }

            if (extension == ".cs" && !comments && around == null
                && selectors is ["--constructor" or "--field", string member] && !string.IsNullOrWhiteSpace(member))
            {
                return CSharpOutline.InspectMember(source, member, selectors[0] == "--constructor");
            }

            if (selectors.Any(item => item is "--constructor" or "--field"))
            {
                return new SourceEditContent { Error = "Use inspect File.cs --constructor 'Type(int)' or inspect File.cs --field Type._name." };
            }

            if (comments)
            {
                var name = selectors.SingleOrDefault();
                return InspectComments(source, name, extension == ".vb");
            }

            if (around != null && selectors.Count == 0)
            {
                return Excerpt(source, around);
            }

            var results = extension == ".cs"
                ? CSharpOutline.Inspect(source, selectors)
                : VisualBasicSource.Inspect(source, selectors);

            return CollectSections(results, around);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new SourceEditContent { Error = $"Could not inspect '{path}'. {exception.Message}" };
        }
    }

    private static SourceEditContent CollectSections(IEnumerable<SourceEditContent> results, string? around)
    {
        var sections = new List<string>();
        foreach (var result in results)
        {
            if (result.Error.Length > 0)
            {
                result.RemainingSource = string.Join(Environment.NewLine, sections);
                return result;
            }

            if (around != null)
            {
                return Excerpt(result.RemainingSource, around, result.FirstLine);
            }

            sections.Add(result.RemainingSource);
        }

        return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, sections) };
    }

    private static SourceEditContent Excerpt(string source, string text, int? methodLine = null)
    {
        const int contextLines = 4;
        const int maxHits = 2;
        var firstLine = methodLine ?? 1;
        var lines = SourceText.From(source).Lines;
        var hits = lines
            .Where(line => source.AsSpan(line.Start, line.Span.Length).Contains(text, StringComparison.Ordinal))
            .Select(line => line.LineNumber)
            .Take(maxHits + 1)
            .ToList();
        if (hits.Count == 0 && methodLine == null)
        {
            return new SourceEditContent { Error = "No exact match. Change the --around text." };
        }

        if (hits.Count == 0)
        {
            return new SourceEditContent
            {
                Error = $"Method found at L{firstLine}-{firstLine + lines.Count - 1}. " +
                    "No exact match. Change the search text or omit --around for the full method.",
            };
        }

        var sections = new List<string>();
        var first = Math.Max(0, hits[0] - contextLines);
        var last = 0;
        for (var index = 0; index < Math.Min(hits.Count, maxHits); index++)
        {
            var start = Math.Max(0, hits[index] - contextLines);
            if (index > 0 && start > last + 1)
            {
                var window = Window(first, last);
                sections.Add(window);
                first = start;
            }

            last = Math.Min(lines.Count - 1, hits[index] + contextLines);
        }

        var lastWindow = Window(first, last);
        sections.Add(lastWindow);
        if (hits.Count > maxHits)
        {
            sections.Add("More matches. Narrow --around.");
        }

        return new SourceEditContent { RemainingSource = string.Join(Environment.NewLine, sections) };

        string Window(int start, int end)
        {
            var block = source[lines[start].Start..lines[end].End];
            return $"L{firstLine + start}-{firstLine + end}{Environment.NewLine}{block}";
        }
    }

    private static SourceEditContent InspectComments(string source, string? name, bool isVisualBasic)
    {
        if (name != null && string.IsNullOrWhiteSpace(name))
        {
            return new SourceEditContent { Error = MethodSelector.MissingName };
        }

        var selection = SourceComments.Select(source, name, isVisualBasic);
        if (selection.Node is not { } scope)
        {
            return new SourceEditContent { Error = selection.Error };
        }

        var lines = new List<string>();
        foreach (var comment in SourceComments.Enumerate(scope))
        {
            var line = comment.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var text = comment.ToFullString().TrimEnd();
            lines.Add($"L{line} {text}");
        }

        var output = lines.Count == 0 ? "No comments." : string.Join(Environment.NewLine, lines);
        return new SourceEditContent { RemainingSource = output };
    }
}
