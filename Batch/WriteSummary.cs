using System.Diagnostics;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;

namespace EditBear.Batch;

internal class WriteSummary
{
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
