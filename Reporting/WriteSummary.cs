using System.Diagnostics;
using EditBear.EditSource;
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
    public string? FormatEdits(FileEditResult result, IReadOnlyList<EditSourceRequest> requests)
    {
        if (!result.Succeeded)
        {
            return null;
        }

        var action = DescribeEdits(requests);
        return Format(result, action);
    }

    public static string DescribeEdits(IReadOnlyList<EditSourceRequest> requests)
    {
        if (requests is not [{ Changes: [var change] }])
        {
            return DescribeGroup(requests);
        }

        var count = ChangeCount(change);
        var action = Describe(change.Operation, count);
        var scope = ChangeScope(change);
        var extraction = change.Operation is EditOperation.Extract or EditOperation.ExtractLines;
        var helper = extraction ? change.Text : string.Empty;
        return InScope(action, scope, helper);
    }

    private static string DescribeGroup(IReadOnlyList<EditSourceRequest> requests)
    {
        var edits = new Dictionary<EditOperation, long>();
        var scope = (string?)null;
        foreach (var change in requests.SelectMany(edit => edit.Changes))
        {
            var selector = ChangeScope(change);
            scope ??= selector;
            if (scope != selector)
            {
                scope = string.Empty;
            }

            var operation = change.Operation == EditOperation.After ? EditOperation.Before : change.Operation;
            edits[operation] = edits.GetValueOrDefault(operation) + ChangeCount(change);
        }

        var actions = edits.Select(edit => Describe(edit.Key, edit.Value)).ToList();
        var action = actions.Count switch
        {
            0 => "applied the edits",
            1 => actions[0],
            2 => $"{actions[0]} and {actions[1]}",
            _ => JoinActions(actions),
        };
        return InScope(action, scope);
    }

    private static long ChangeCount(SourceChange change)
    {
        return change.Operation switch
        {
            EditOperation.Replace when change.Total != null => change.MatchedCount,
            EditOperation.Replace when change.HasPattern => (long)change.ExpectedMatches * change.MatchedMethods.Count,
            EditOperation.Replace or EditOperation.ReplaceComment => change.ExpectedMatches,
            EditOperation.Properties => change.Properties.Count,
            _ => 1,
        };
    }

    private static string ChangeScope(SourceChange change)
    {
        return change.Operation == EditOperation.Body ? change.Find : change.Scope;
    }

    private static string InScope(string action, string? scope, string helper = "")
    {
        if (string.IsNullOrEmpty(scope))
        {
            return action;
        }

        var method = new MethodSelector(scope).Method;
        if (!SyntaxFacts.IsValidIdentifier(method))
        {
            return action;
        }

        return helper.Length > 0 && SyntaxFacts.IsValidIdentifier(helper)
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
            EditOperation.ReplaceComment => $"made {Count(count, "comment replacement")}",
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
