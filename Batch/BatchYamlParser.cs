using System.Text.RegularExpressions;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class BatchYamlParser
{
    private const string ExtractEnums = "extract-enums";
    private const string ExtractTypes = "extract-types";
    private const string CreateClasses = "create-classes";
    private const string Edit = "edit";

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
            if (complete != null && line == ":complete" && operation == Edit)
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
                var stepError = FinishStep(operation, fields, steps.Add, stepLineNumber);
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

        var finalError = FinishStep(operation, fields, steps.Add, stepLineNumber);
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
        if (operation == ExtractTypes && fields.Count == 1 && fields.TryGetValue("from", out var source))
        {
            var previewRequest = new ExtractTypesRequest { SourcePath = source, ExtractAll = true };
            preview(previewRequest);
            return;
        }

        // An unfinished step is valid while typing. Only commit it at a step boundary
        FinishStep(operation, fields, preview, stepLineNumber);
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
            "names" when operation != Edit => NamesValue,
            "from" when operation is ExtractEnums or ExtractTypes or Edit => PathValue,
            "in" when operation == Edit => MethodValue,
            "find" when operation == Edit => LiteralValue,
            "count" when operation == Edit => CountValue,
            _ when operation == Edit && SourceChange.ParseOperation(key).HasValue => LiteralValue,
            "directory" when operation == CreateClasses => PathValue,
            "namespace" when operation == CreateClasses => NamespaceValue,
            "accessibility" or "modifier" when operation == CreateClasses => OptionValue,
            _ => null,
        };

        var valueMatch = pattern?.Match(field.Groups["value"].Value);
        if (valueMatch is null || !valueMatch.Success)
        {
            var expected = operation switch
            {
                CreateClasses => "'directory: Path', 'namespace: Sample.Name', 'names: [FirstClass, NextClass]', 'accessibility: public|internal', or 'modifier: plain|sealed|abstract|static'",
                Edit => "from: Path.cs, find: 'literal', and one single-quoted replace, before or after value",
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

    private static string FinishStep(
        string operation,
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber)
    {
        return operation switch
        {
            CreateClasses => FinishCreation(fields, accept, lineNumber),
            Edit => FinishEdit(fields, accept, lineNumber),
            _ => FinishExtraction(operation, fields, accept, lineNumber),
        };
    }

    private static string FinishEdit(
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber)
    {
        var hasCount = fields.TryGetValue("count", out var count);
        var expectedMatches = hasCount ? SourceChange.ParseCount(count) : 1;
        if (expectedMatches == null || hasCount && !fields.ContainsKey("replace"))
        {
            return $"Line {lineNumber}: count requires replace and a positive number of matches.";
        }

        var from = fields.GetValueOrDefault("from", string.Empty);
        var key = fields.Keys.FirstOrDefault(key => key is not ("from" or "find" or "count" or "in")) ?? string.Empty;
        var edit = SourceChange.ParseOperation(key);
        var expectedFields = 3 + (hasCount ? 1 : 0) + (fields.ContainsKey("in") ? 1 : 0);
        if (!edit.HasValue || fields.Count != expectedFields || string.IsNullOrWhiteSpace(from) || !fields.TryGetValue("find", out var find))
        {
            return $"Line {lineNumber}: edit needs 'from', 'find' and exactly one of 'replace', 'before' or 'after'.";
        }

        var change = new SourceChange
        {
            Scope = fields.GetValueOrDefault("in", string.Empty),
            Find = find,
            Operation = edit.Value,
            Text = fields[key],
            ExpectedMatches = expectedMatches.Value,
        };
        var request = new EditSourceRequest { SourcePath = from, Changes = [change] };
        accept(request);
        return string.Empty;
    }

    private static string FinishExtraction(
        string operation,
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber)
    {
        var from = fields.GetValueOrDefault("from", string.Empty);
        if (string.IsNullOrWhiteSpace(from) || !fields.TryGetValue("names", out var names))
        {
            return $"Line {lineNumber}: each '{operation}' step needs 'from' and 'names'.";
        }

        var declarationNames = names.Split(',', StringSplitOptions.TrimEntries).ToList();
        if (operation == ExtractTypes)
        {
            var types = new ExtractTypesRequest { SourcePath = from, TypeNames = declarationNames };
            accept(types);
            return string.Empty;
        }

        var enums = new ExtractEnumsRequest { SourcePath = from, EnumNames = declarationNames };
        accept(enums);
        return string.Empty;
    }

    private static string FinishCreation(
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber)
    {
        var directory = fields.GetValueOrDefault("directory", string.Empty);
        if (string.IsNullOrWhiteSpace(directory)
            || !fields.TryGetValue("namespace", out var classNamespace)
            || !fields.TryGetValue("names", out var names))
        {
            return $"Line {lineNumber}: each 'create-classes' step needs 'directory', 'namespace', and 'names'.";
        }

        var accessibility = fields.GetValueOrDefault("accessibility") switch
        {
            null => ClassDefinition.DefaultAccessibility,
            "public" => ClassAccessibility.Public,
            "internal" => ClassAccessibility.Internal,
            _ => (ClassAccessibility?)null,
        };
        if (!accessibility.HasValue)
        {
            return $"Line {lineNumber}: 'accessibility' must be 'public' or 'internal'.";
        }

        var modifier = fields.GetValueOrDefault("modifier") switch
        {
            null => ClassDefinition.DefaultModifier,
            "plain" => ClassModifier.None,
            "sealed" => ClassModifier.Sealed,
            "abstract" => ClassModifier.Abstract,
            "static" => ClassModifier.Static,
            _ => (ClassModifier?)null,
        };
        if (!modifier.HasValue)
        {
            return $"Line {lineNumber}: 'modifier' must be 'plain', 'sealed', 'abstract', or 'static'.";
        }

        var request = new CreateClassFilesRequest
        {
            DirectoryPath = directory,
            Namespace = classNamespace,
            Classes = new CreateClassesRequest
            {
                ClassNames = names.Split(',', StringSplitOptions.TrimEntries).ToList(),
                Accessibility = accessibility.Value,
                Modifier = modifier.Value,
            },
        };
        accept(request);
        return string.Empty;
    }
}
