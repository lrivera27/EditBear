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

    public bool TryParse(
        Func<string?> readLine,
        out List<IFileEditRequest> steps,
        out string error,
        Action<IFileEditRequest>? preview = null,
        Action<string, string>? complete = null)
    {
        steps = [];
        error = string.Empty;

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
                complete(fields.GetValueOrDefault("from", string.Empty), fields.GetValueOrDefault("in", string.Empty));
                continue;
            }

            if (line.Length == 0 || line.TrimStart(' ').StartsWith('#'))
            {
                continue;
            }

            if (!hasHeader && !Header.IsMatch(line))
            {
                error = $"Line {lineNumber}: expected 'steps:'.";
                return false;
            }

            if (!hasHeader)
            {
                hasHeader = true;
                continue;
            }

            var step = Step.Match(line);
            if (step.Success && operation.Length > 0 && !TryFinishStep(operation, fields, steps.Add, stepLineNumber, out error))
            {
                return false;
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
                error = $"Line {lineNumber}: expected an indented '- edit:', '- extract-enums:', '- extract-types:', or '- create-classes:' step.";
                return false;
            }

            if (!TryReadField(operation, line, fields, lineNumber, out error))
            {
                return false;
            }

            if (preview is not null)
            {
                PreviewField(operation, fields, stepLineNumber, preview);
            }
        }

        if (operation.Length == 0)
        {
            error = "The batch must have 'steps:' and at least one supported step.";
            return false;
        }

        return TryFinishStep(operation, fields, steps.Add, stepLineNumber, out error);
    }

    private static void PreviewField(
        string operation,
        Dictionary<string, string> fields,
        int stepLineNumber,
        Action<IFileEditRequest> preview)
    {
        if (operation == ExtractTypes && fields.Count == 1 && fields.TryGetValue("from", out var source))
        {
            preview(new ExtractTypesRequest { SourcePath = source, ExtractAll = true });
            return;
        }

        // An unfinished step is valid while typing. Only commit it at a step boundary
        TryFinishStep(operation, fields, preview, stepLineNumber, out _);
    }

    private static bool TryReadField(
        string operation,
        string line,
        Dictionary<string, string> fields,
        int lineNumber,
        out string error)
    {
        error = string.Empty;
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
            error = $"Line {lineNumber}: expected {expected} under the step. Use single quotes for paths with spaces or special characters.";
            return false;
        }

        var quoted = valueMatch.Groups["quoted"];
        var value = quoted.Success ? quoted.Value.Replace("''", "'") : valueMatch.Groups["plain"].Value;
        if (!fields.TryAdd(key, value))
        {
            error = $"Line {lineNumber}: '{key}' already appears in this step.";
            return false;
        }

        return true;
    }

    private static bool TryFinishStep(
        string operation,
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber,
        out string error)
    {
        if (operation == CreateClasses)
        {
            return TryFinishCreation(fields, accept, lineNumber, out error);
        }

        error = string.Empty;
        var from = fields.GetValueOrDefault("from", string.Empty);
        if (operation == Edit)
        {
            var expectedMatches = 1;
            var hasCount = fields.TryGetValue("count", out var count);
            if (hasCount
                && (!fields.ContainsKey("replace") || !SourceChange.TryParseCount(count, out expectedMatches)))
            {
                error = $"Line {lineNumber}: count requires replace and a positive number of matches.";
                return false;
            }

            var key = fields.Keys.FirstOrDefault(key => key is not ("from" or "find" or "count" or "in")) ?? string.Empty;
            var edit = SourceChange.ParseOperation(key);
            var expectedFields = 3 + (hasCount ? 1 : 0) + (fields.ContainsKey("in") ? 1 : 0);
            if (!edit.HasValue || fields.Count != expectedFields || string.IsNullOrWhiteSpace(from) || !fields.TryGetValue("find", out var find))
            {
                error = $"Line {lineNumber}: edit needs 'from', 'find' and exactly one of 'replace', 'before' or 'after'.";
                return false;
            }

            var change = new SourceChange
            {
                Scope = fields.GetValueOrDefault("in", string.Empty),
                Find = find,
                Operation = edit.Value,
                Text = fields[key],
                ExpectedMatches = expectedMatches,
            };
            accept(new EditSourceRequest { SourcePath = from, Changes = [change] });
            return true;
        }

        if (string.IsNullOrWhiteSpace(from) || !fields.TryGetValue("names", out var names))
        {
            error = $"Line {lineNumber}: each '{operation}' step needs 'from' and 'names'.";
            return false;
        }

        var declarationNames = names.Split(',', StringSplitOptions.TrimEntries).ToList();
        if (operation == ExtractTypes)
        {
            accept(new ExtractTypesRequest { SourcePath = from, TypeNames = declarationNames });
            return true;
        }

        accept(new ExtractEnumsRequest
        {
            SourcePath = from,
            EnumNames = declarationNames,
        });
        return true;
    }

    private static bool TryFinishCreation(
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber,
        out string error)
    {
        error = string.Empty;
        var directory = fields.GetValueOrDefault("directory", string.Empty);
        if (string.IsNullOrWhiteSpace(directory)
            || !fields.TryGetValue("namespace", out var classNamespace)
            || !fields.TryGetValue("names", out var names))
        {
            error = $"Line {lineNumber}: each 'create-classes' step needs 'directory', 'namespace', and 'names'.";
            return false;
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
            error = $"Line {lineNumber}: 'accessibility' must be 'public' or 'internal'.";
            return false;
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
            error = $"Line {lineNumber}: 'modifier' must be 'plain', 'sealed', 'abstract', or 'static'.";
            return false;
        }

        accept(new CreateClassFilesRequest
        {
            DirectoryPath = directory,
            Namespace = classNamespace,
            Classes = new CreateClassesRequest
            {
                ClassNames = names.Split(',', StringSplitOptions.TrimEntries).ToList(),
                Accessibility = accessibility.Value,
                Modifier = modifier.Value,
            },
        });
        return true;
    }
}
