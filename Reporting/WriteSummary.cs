using System.Diagnostics;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Reporting;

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
    public string? FormatSteps(FileEditResult result, IReadOnlyList<IFileEditRequest> steps)
    {
        if (!result.Succeeded)
        {
            return null;
        }

        var action = DescribeSteps(steps);
        return Format(result, action);
    }

    public static string DescribeSteps(IReadOnlyList<IFileEditRequest> steps)
    {
        var edits = new Dictionary<EditOperation, long>();
        var scope = (string?)null;
        var helper = string.Empty;
        foreach (var change in steps.OfType<EditSourceRequest>().SelectMany(edit => edit.Changes))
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

        var actions = edits.Select(edit => Describe(edit.Key, edit.Value)).ToList();
        var types = steps.OfType<ExtractTypesRequest>().Sum(step => (long)step.TypeNames.Count);
        var enums = steps.OfType<ExtractEnumsRequest>().Sum(step => (long)step.EnumNames.Count);
        var classes = steps.OfType<CreateClassFilesRequest>().Sum(step => (long)step.Classes.ClassNames.Count);
        if (types > 0)
        {
            var count = Count(types, "type");
            actions.Add($"extracted {count}");
        }

        if (enums > 0)
        {
            var count = Count(enums, "enum");
            actions.Add($"extracted {count}");
        }

        if (classes > 0)
        {
            var count = Count(classes, "class", "classes");
            actions.Add($"created {count}");
        }

        var action = actions.Count switch
        {
            0 => "applied the batch",
            1 => actions[0],
            2 => $"{actions[0]} and {actions[1]}",
            _ => JoinActions(actions),
        };
        if (string.IsNullOrEmpty(scope) || types > 0 || enums > 0 || classes > 0)
        {
            return action;
        }

        var method = new MethodSelector(scope).Method;
        if (!SyntaxFacts.IsValidIdentifier(method))
        {
            return action;
        }

        return edits.Count == 1 && edits.Values.Single() == 1 && SyntaxFacts.IsValidIdentifier(helper)
            ? $"extracted {helper} from {method}"
            : $"{action} in {method}";
    }

    private static string JoinActions(List<string> actions)
    {
        var preceding = actions.SkipLast(1);
        return string.Join(", ", preceding) + ", and " + actions[^1];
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
