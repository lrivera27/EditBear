using System.Text.RegularExpressions;
using EditBear.EditSource;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class BatchYamlParser
{
    // The batch command accepts a fixed YAML shape with indented mappings and an inline list of names
    private static readonly Regex Header = new(@"\Asteps:(?: +\#.*)?\z");
    private static readonly Regex Step = new(@"\A {2}- (?<operation>extract-enums|extract-types|create-classes|edit):(?: +\#.*)?\z");
    private static readonly Regex Field = new(@"\A {6}(?<key>[a-z]+): +(?<value>.+)\z");
    private static readonly Regex PathValue = new(@"\A(?:'(?<quoted>(?:[^'\t]|'')+)'|(?<plain>(?:[A-Za-z]:(?=[/\\]))?[\w./\\][\w./\\\-]*))(?: +\#.*)?\z");
    private static readonly Regex NamesValue = new(@"\A\[ *(?<plain>[A-Za-z_][A-Za-z0-9_]*(?: *, *[A-Za-z_][A-Za-z0-9_]*)*) *\](?: +\#.*)?\z");
    private static readonly Regex MethodValue = new(@"\A(?:'(?<quoted>[^'\t]+)'|(?<plain>[\w.]+))(?: +\#.*)?\z");
    private static readonly Regex NamespaceValue = new(@"\A(?<plain>[\w.]+)(?: +\#.*)?\z");
    private static readonly Regex OptionValue = new(@"\A(?<plain>[a-z]+)(?: +\#.*)?\z");
    private static readonly Regex CountValue = new(@"\A(?<plain>[0-9]+)(?: +\#.*)?\z");
    private static readonly Regex LiteralValue = new(@"\A'(?<quoted>(?:[^']|'')*)'(?: +\#.*)?\z");

    public BatchParseResult Parse(
        Func<string?> readLine,
        Action<IFileEditRequest>? preview = null,
        Action<string, string>? complete = null)
    {
        var steps = new List<IFileEditRequest>();
        var hasHeader = false;
        var lineNumber = 0;
        var stepLineNumber = 0;
        var operation = string.Empty;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        while (readLine() is { } rawLine)
        {
            lineNumber++;
            var line = rawLine.TrimEnd(' ');
            if (complete != null && line == ":complete" && operation == BatchYamlStep.Edit)
            {
                var path = fields.GetValueOrDefault("from", string.Empty);
                var scope = fields.GetValueOrDefault("in", string.Empty);
                complete(path, scope);
                continue;
            }

            if (line.Length == 0 || line.TrimStart(' ').StartsWith('#'))
            {
                continue;
            }

            if (!hasHeader && !Header.IsMatch(line))
            {
                return new BatchParseResult { Error = $"Line {lineNumber}: expected 'steps:'." };
            }

            if (!hasHeader)
            {
                hasHeader = true;
                continue;
            }

            var step = Step.Match(line);
            if (step.Success && operation.Length > 0)
            {
                var stepError = BatchYamlStep.Build(operation, fields, steps.Add, stepLineNumber);
                if (stepError.Length > 0)
                {
                    return new BatchParseResult { Error = stepError };
                }
            }

            if (step.Success)
            {
                operation = step.Groups["operation"].Value;
                stepLineNumber = lineNumber;
                fields.Clear();
                continue;
            }

            if (operation.Length == 0)
            {
                return new BatchParseResult
                {
                    Error = $"Line {lineNumber}: expected an indented '- edit:', '- extract-enums:', '- extract-types:', or '- create-classes:' step.",
                };
            }

            var fieldError = ReadField(operation, line, fields, lineNumber);
            if (fieldError.Length > 0)
            {
                return new BatchParseResult { Error = fieldError };
            }

            if (preview is not null)
            {
                PreviewField(operation, fields, stepLineNumber, preview);
            }
        }

        if (operation.Length == 0)
        {
            return new BatchParseResult { Error = "The batch must have 'steps:' and at least one supported step." };
        }

        var finalError = BatchYamlStep.Build(operation, fields, steps.Add, stepLineNumber);
        return finalError.Length > 0
            ? new BatchParseResult { Error = finalError }
            : new BatchParseResult { Steps = steps };
    }

    private static void PreviewField(
        string operation,
        Dictionary<string, string> fields,
        int stepLineNumber,
        Action<IFileEditRequest> preview)
    {
        if (operation == BatchYamlStep.ExtractTypes && fields.Count == 1 && fields.TryGetValue("from", out var source))
        {
            var previewRequest = new ExtractTypesRequest { SourcePath = source, ExtractAll = true };
            preview(previewRequest);
            return;
        }

        // An unfinished step is valid while typing. Only commit it at a step boundary
        BatchYamlStep.Build(operation, fields, preview, stepLineNumber);
    }

    private static string ReadField(
        string operation,
        string line,
        Dictionary<string, string> fields,
        int lineNumber)
    {
        var field = Field.Match(line);
        var key = field.Groups["key"].Value;
        var pattern = key switch
        {
            "names" when operation != BatchYamlStep.Edit => NamesValue,
            "from" when operation is BatchYamlStep.ExtractEnums or BatchYamlStep.ExtractTypes or BatchYamlStep.Edit => PathValue,
            "in" when operation == BatchYamlStep.Edit => MethodValue,
            "find" when operation == BatchYamlStep.Edit => LiteralValue,
            "count" when operation == BatchYamlStep.Edit => CountValue,
            _ when operation == BatchYamlStep.Edit && SourceChange.ParseOperation(key).HasValue => LiteralValue,
            "directory" when operation == BatchYamlStep.CreateClasses => PathValue,
            "namespace" when operation == BatchYamlStep.CreateClasses => NamespaceValue,
            "accessibility" or "modifier" when operation == BatchYamlStep.CreateClasses => OptionValue,
            _ => null,
        };

        var valueMatch = pattern?.Match(field.Groups["value"].Value);
        if (valueMatch is null || !valueMatch.Success)
        {
            var expected = operation switch
            {
                BatchYamlStep.CreateClasses => "'directory: Path', 'namespace: Sample.Name', 'names: [FirstClass, NextClass]', 'accessibility: public|internal', or 'modifier: plain|sealed|abstract|static'",
                BatchYamlStep.Edit => "from: Path.cs, find: 'literal', and one single-quoted replace, before or after value",
                _ => "'from: Path.cs' or 'names: [FirstName, NextName]'",
            };
            return $"Line {lineNumber}: expected {expected} under the step. Use single quotes for paths with spaces or special characters.";
        }

        var quoted = valueMatch.Groups["quoted"];
        var value = quoted.Success ? quoted.Value.Replace("''", "'") : valueMatch.Groups["plain"].Value;
        if (!fields.TryAdd(key, value))
        {
            return $"Line {lineNumber}: '{key}' already appears in this step.";
        }

        return string.Empty;
    }
}
