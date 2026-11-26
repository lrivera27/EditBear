using System.Text.RegularExpressions;
using EditBear.ExtractEnums;

namespace EditBear.Batch;

internal class BatchYamlParser
{
    // The batch command accepts a fixed YAML shape with indented mappings and an inline list of names
    private static readonly Regex Header = new(@"\Asteps:(?: +\#.*)?\z");
    private static readonly Regex Step = new(@"\A {2}- extract-enums:(?: +\#.*)?\z");
    private static readonly Regex From = new(@"\A {6}from: +(?:'(?<quoted>(?:[^'\t]|'')+)'|(?<plain>(?:[A-Za-z]:(?=[/\\]))?[\w./\\][\w./\\-]*))(?: +\#.*)?\z");
    private static readonly Regex Names = new(@"\A {6}names: +\[ *(?<names>[A-Za-z_][A-Za-z0-9_]*(?: *, *[A-Za-z_][A-Za-z0-9_]*)*) *\](?: +\#.*)?\z");

    public bool TryParse(TextReader reader, out List<ExtractEnumsRequest> steps, out string error)
    {
        steps = [];
        error = string.Empty;

        var hasHeader = false;
        var lineNumber = 0;
        var stepLineNumber = 0;
        ExtractEnumsRequest? current = null;
        while (reader.ReadLine() is { } rawLine)
        {
            lineNumber++;
            var line = rawLine.TrimEnd(' ');
            if (line.Length == 0 || line.TrimStart(' ').StartsWith('#'))
            {
                continue;
            }

            if (!hasHeader)
            {
                if (!Header.IsMatch(line))
                {
                    error = $"Line {lineNumber}: expected 'steps:'.";
                    return false;
                }

                hasHeader = true;
                continue;
            }

            if (Step.IsMatch(line))
            {
                if (current is not null && !TryFinishStep(current, steps, stepLineNumber, out error))
                {
                    return false;
                }

                current = new ExtractEnumsRequest();
                stepLineNumber = lineNumber;
                continue;
            }

            if (current is null)
            {
                error = $"Line {lineNumber}: expected an indented '- extract-enums:' step.";
                return false;
            }

            if (!TryReadField(line, current, lineNumber, out error))
            {
                return false;
            }
        }

        if (current is null)
        {
            error = "The batch must have 'steps:' and at least one 'extract-enums' step.";
            return false;
        }

        return TryFinishStep(current, steps, stepLineNumber, out error);
    }

    private static bool TryReadField(string line, ExtractEnumsRequest step, int lineNumber, out string error)
    {
        error = string.Empty;

        var from = From.Match(line);
        if (from.Success)
        {
            if (step.SourcePath.Length > 0)
            {
                error = $"Line {lineNumber}: 'from' already appears in this step.";
                return false;
            }

            var quotedPath = from.Groups["quoted"];
            step.SourcePath = quotedPath.Success ? quotedPath.Value.Replace("''", "'") : from.Groups["plain"].Value;
            return true;
        }

        var names = Names.Match(line);
        if (names.Success)
        {
            if (step.EnumNames.Count > 0)
            {
                error = $"Line {lineNumber}: 'names' already appears in this step.";
                return false;
            }

            step.EnumNames = names.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries).ToList();
            return true;
        }

        error = $"Line {lineNumber}: expected 'from: Path.cs' or 'names: [FirstEnum, NextEnum]' under the step. Use single quotes for paths with spaces or special characters.";
        return false;
    }

    private static bool TryFinishStep(ExtractEnumsRequest step, List<ExtractEnumsRequest> steps, int lineNumber, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(step.SourcePath) || step.EnumNames.Count == 0)
        {
            error = $"Line {lineNumber}: each 'extract-enums' step needs 'from' and 'names'.";
            return false;
        }

        steps.Add(step);
        return true;
    }
}
