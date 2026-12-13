using System.Diagnostics;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class WriteSummary
{
    private const int MinimumGroupSize = 3;
    private readonly long _start = Stopwatch.GetTimestamp();

    public string? Format(FileEditResult result, string action)
    {
        var files = result.ChangedFilePaths.Count;
        if (!result.Succeeded || files == 0)
        {
            return null;
        }

        var milliseconds = (long)Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
        var elapsed = milliseconds == 0 ? "<1 ms" : $"{milliseconds} ms";
        return $"🐻 EditBear {action}. Verified {Count(files, "file")} in {elapsed}.";
    }

    // Print the directory and extension once. Never imply that an unlisted file was changed
    public static IEnumerable<string> GroupPaths(IEnumerable<string> paths)
    {
        foreach (var directory in paths.GroupBy(path => Path.GetDirectoryName(path)))
        {
            var location = string.IsNullOrEmpty(directory.Key) ? string.Empty : $" in {directory.Key}";
            foreach (var group in directory.GroupBy(path => Path.GetExtension(path)))
            {
                var names = group.Select(path => Path.GetFileNameWithoutExtension(path)).ToList();
                if (names.Count < MinimumGroupSize || group.Key is not (".cs" or ".vb")
                    || names.Any(name => name.Length == 0 || name.Any(c => char.IsWhiteSpace(c) || c is '{' or '}')))
                {
                    foreach (var path in group)
                    {
                        yield return path;
                    }

                    continue;
                }

                var labels = names.GroupBy(SeriesPrefix).Select(FormatSeries);
                yield return $"{group.Key} files{location}{Environment.NewLine}  {string.Join(" ", labels)}";
            }
        }
    }

    private static string SeriesPrefix(string name)
    {
        var end = name.Length;
        while (end > 0 && char.IsAsciiDigit(name[end - 1]))
        {
            end--;
        }

        return name[..end];
    }

    private static string FormatSeries(IGrouping<string, string> files)
    {
        var prefix = files.Key;
        if (prefix.Length == 0 || files.Count() < MinimumGroupSize)
        {
            return string.Join(" ", files);
        }

        // Only compress an exact, unpadded sequence. Discovery order can put Item10 before Item2
        var numbers = new HashSet<int>();
        foreach (var name in files)
        {
            var digits = name.AsSpan(prefix.Length);
            if (digits.Length > 1 && digits[0] == '0' || !int.TryParse(digits, out var number) || !numbers.Add(number))
            {
                return string.Join(" ", files);
            }
        }

        var first = numbers.Min();
        var last = numbers.Max();
        return last - first == numbers.Count - 1 ? $"{prefix}{{{first}..{last}}}" : string.Join(" ", files);
    }

    public static string Count(long count, string noun, string plural = "")
    {
        var label = count == 1 ? noun : plural.Length > 0 ? plural : noun + "s";
        return $"{count} {label}";
    }

    // Use the same expanded requests as the writer. Never repeat a search or print edit operands
    public string? FormatSteps(FileEditResult result, IEnumerable<IFileEditRequest> steps)
    {
        if (!result.Succeeded)
        {
            return null;
        }

        return Format(result, DescribeSteps(steps));
    }

    public static string DescribeSteps(IEnumerable<IFileEditRequest> steps)
    {
        var edits = new Dictionary<EditOperation, long>();
        var scope = (string?)null;
        var helper = string.Empty;
        var types = 0;
        var enums = 0;
        var classes = 0;
        foreach (var step in steps)
        {
            switch (step)
            {
                case EditSourceRequest edit:
                    foreach (var change in edit.Changes)
                    {
                        var selector = change.Operation == EditOperation.Body ? change.Find : change.Scope;
                        scope ??= selector;
                        if (scope != selector)
                        {
                            scope = string.Empty;
                        }

                        var operation = change.Operation == EditOperation.After ? EditOperation.Before : change.Operation;
                        if (operation is EditOperation.Extract or EditOperation.ExtractLines)
                        {
                            helper = change.Text;
                        }

                        var count = operation switch
                        {
                            EditOperation.Replace => change.ExpectedMatches,
                            EditOperation.Properties => change.Properties.Count,
                            _ => 1,
                        };
                        edits[operation] = edits.GetValueOrDefault(operation) + count;
                    }

                    break;
                case ExtractTypesRequest extraction:
                    types += extraction.TypeNames.Count;
                    break;
                case ExtractEnumsRequest extraction:
                    enums += extraction.EnumNames.Count;
                    break;
                case CreateClassFilesRequest creation:
                    classes += creation.Classes.ClassNames.Count;
                    break;
            }
        }

        var actions = edits.Select(edit => Describe(edit.Key, edit.Value)).ToList();
        if (types > 0)
        {
            actions.Add($"extracted {Count(types, "type")}");
        }

        if (enums > 0)
        {
            actions.Add($"extracted {Count(enums, "enum")}");
        }

        if (classes > 0)
        {
            actions.Add($"created {Count(classes, "class", "classes")}");
        }

        var action = actions.Count switch
        {
            0 => "applied the batch",
            1 => actions[0],
            2 => $"{actions[0]} and {actions[1]}",
            _ => string.Join(", ", actions.Take(actions.Count - 1)) + ", and " + actions[^1],
        };
        if (!string.IsNullOrEmpty(scope) && types == 0 && enums == 0 && classes == 0)
        {
            var method = new MethodSelector(scope).Method;
            if (Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(method))
            {
                if (edits.Count == 1 && edits.Values.Single() == 1 && Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(helper))
                {
                    return $"extracted {helper} from {method}";
                }

                action += $" in {method}";
            }
        }

        return action;
    }

    private static string Describe(EditOperation operation, long count)
    {
        return operation switch
        {
            EditOperation.Replace => $"made {Count(count, "replacement")}",
            EditOperation.Between => $"replaced {Count(count, "section")}",
            EditOperation.Before or EditOperation.After => $"made {Count(count, "insertion")}",
            EditOperation.Body => $"updated {Count(count, "method body", "method bodies")}",
            EditOperation.AddMethod => $"added {Count(count, "method")}",
            EditOperation.Properties => $"added {Count(count, "property", "properties")}",
            EditOperation.AddDependency => $"added {Count(count, "dependency", "dependencies")}",
            EditOperation.Rename => $"renamed {Count(count, "local")}",
            EditOperation.Extract or EditOperation.ExtractLines => $"extracted {Count(count, "helper")}",
            _ => $"made {Count(count, "edit")}",
        };
    }
}
