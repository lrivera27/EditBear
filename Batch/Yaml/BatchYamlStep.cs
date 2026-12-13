using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal static class BatchYamlStep
{
    public const string ExtractEnums = "extract-enums";
    public const string ExtractTypes = "extract-types";
    public const string CreateClasses = "create-classes";
    public const string Edit = "edit";

    public static string Build(
        string operation,
        Dictionary<string, string> fields,
        Action<IFileEditRequest> accept,
        int lineNumber)
    {
        return operation switch
        {
            CreateClasses => BuildCreation(fields, accept, lineNumber),
            Edit => BuildEdit(fields, accept, lineNumber),
            _ => BuildExtraction(operation, fields, accept, lineNumber),
        };
    }

    private static string BuildEdit(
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

    private static string BuildExtraction(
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

    private static string BuildCreation(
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
