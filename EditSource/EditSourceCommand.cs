using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.EditSource;

internal class EditSourceCommand(EditSourceOrchestrator workflow)
{
    private const string Usage = "Usage: edit File ... [--in Method] --replace Old New [--next ...] --apply|--preview. See --help edit or edit --help OPTION.";

    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary, List<string> references)
    {
        if (arguments.Count < 2)
        {
            Console.Error.WriteLine(Usage);
            return 1;
        }

        var projectReferences = arguments[1] == "--project-references";
        var check = projectReferences || arguments[1] == "--check";
        var start = check ? 2 : 1;
        var checkFormat = start < arguments.Count && arguments[start] == "--check-format";
        if (checkFormat)
        {
            start++;
        }

        var option = start < arguments.Count ? arguments[start] : string.Empty;
        var style = option switch
        {
            "--details" => EditReportStyle.Details,
            "--compact" => EditReportStyle.Compact,
            _ => EditReportStyle.Standard,
        };
        if (style == EditReportStyle.Compact && arguments[^1] != "--preview")
        {
            Console.Error.WriteLine("Use --compact only with --preview. Remove --compact before --apply.");
            return 1;
        }

        if (style != EditReportStyle.Standard)
        {
            start++;
        }

        var preview = arguments[^1] != "--apply";
        var groups = Parse(arguments, start, preview);
        if (groups == null)
        {
            return 1;
        }

        var hasMode = arguments[^1] is "--preview" or "--apply";
        var result = workflow.Orchestrate(groups, preview, check, references, projectReferences, checkFormat);
        if (checkFormat && result.Files.Succeeded)
        {
            Console.WriteLine("Checked changed XML doc gaps and C# block spacing.");
        }

        var report = summary?.FormatEdits(result.Files, result.Requests);
        var status = FileEditReport.PrintEdits(result, preview, report, groups.Count > 1, style);
        if (!hasMode)
        {
            Console.Error.WriteLine("No mode. Preview only. End with --apply to write or --preview to check.");
            return 1;
        }

        return status;
    }

    public static EditSourceCommand Create()
    {
        var resolveTargets = new ResolveEditTargetsUseCase();
        var planSourceEdit = new SourceEditPlanner();
        var textEdits = new SourceTextEdits(planSourceEdit);
        var planFiles = new PlanEditFilesUseCase(textEdits);
        var planChanges = new PlanSourceChangesUseCase();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var loadProject = new LoadEditProjectUseCase();
        var checkProjects = new CheckEditProjectsUseCase();
        var workflow = new EditSourceOrchestrator(
            resolveTargets,
            loadProject,
            planChanges,
            checkProjects,
            planFiles,
            applyEdits);
        return new EditSourceCommand(workflow);
    }

    internal static List<EditSourceGroup>? Parse(IReadOnlyList<string> arguments, int start, bool preview)
    {
        var hasMode = arguments[^1] is "--preview" or "--apply";
        var modeIndex = hasMode ? arguments.Count - 1 : arguments.Count;
        var groups = new List<EditSourceGroup>();
        var index = start;
        while (true)
        {
            var each = index < modeIndex && arguments[index] == "--each";
            if (each)
            {
                index++;
            }

            var paths = new List<string>();
            while (index < modeIndex && !arguments[index].StartsWith("--", StringComparison.Ordinal))
            {
                paths.Add(arguments[index++]);
            }

            if (each && !ExpandDirectories(paths))
            {
                Console.Error.WriteLine("Use --each Relative/File.cs Folder1 Folder2 with explicit paths and no patterns.");
                return null;
            }

            if (paths.Count == 0)
            {
                var message = groups.Count == 0 ? Usage : "Supply a file path after --next, even for the same file.";
                Console.Error.WriteLine(message);
                return null;
            }

            // A separator is special only in option position. Any literal can be "--next"
            var changes = new List<SourceChange>();
            var selector = (MethodSelector?)null;
            var methodCounts = new List<int>();
            while (index < modeIndex && arguments[index] != "--next")
            {
                if (changes.Count > 0 && !arguments[index].StartsWith("--", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine($"Unexpected argument after change {changes.Count} in group {groups.Count + 1}. "
                        + "Pass each value as one argument. Use --next before another file.");
                    return null;
                }

                var option = arguments[index];
                var countedScope = option.StartsWith("--in=", StringComparison.Ordinal);
                var startsScope = option == "--in" || countedScope;
                if (startsScope && (index + 2 >= modeIndex || string.IsNullOrWhiteSpace(arguments[index + 1])))
                {
                    Console.Error.WriteLine("Use --in Method followed by an edit." + MethodSelector.OutlineHint);
                    return null;
                }

                if (startsScope)
                {
                    selector = new MethodSelector(arguments[index + 1]);
                    methodCounts = countedScope ? ParseCounts(option["--in=".Length..]) : [];
                    index += 2;
                }

                if (countedScope && (selector?.HasPattern != true || methodCounts.Count == 0))
                {
                    Console.Error.WriteLine("Use a positive method count and a pattern, e.g. --in=3 'Load*' or --in=1,2 for two files.");
                    return null;
                }

                var length = ChangeLength(arguments, index, modeIndex);
                var change = ParseChange(arguments, index, length);
                if (change == null)
                {
                    return null;
                }

                if (selector == null && change.Operation is EditOperation.Rename or EditOperation.Extract or EditOperation.ExtractLines)
                {
                    Console.Error.WriteLine("Use --in Method before --rename, --extract or --extract-lines.");
                    return null;
                }

                if (selector != null && change.Operation is EditOperation.AddMethod or EditOperation.Properties
                    or EditOperation.AddDependency or EditOperation.Body)
                {
                    Console.Error.WriteLine("Place file-level changes before --in.");
                    return null;
                }

                if (selector?.HasPattern == true && !change.IsLiteral && change.Operation != EditOperation.Rename)
                {
                    Console.Error.WriteLine("Use one exact method for extraction, without a method pattern.");
                    return null;
                }

                if (selector?.HasPattern == true && change.Operation != EditOperation.Replace && !preview && methodCounts.Count == 0)
                {
                    Console.Error.WriteLine("Preview the method pattern first, then use --in=N with the expected method count.");
                    return null;
                }

                if (change.Total != null && selector != null)
                {
                    Console.Error.WriteLine("Use --replace-total at file level, before --in.");
                    return null;
                }

                if (!preview && change.Total is { Expected: null })
                {
                    Console.Error.WriteLine("Run --preview first, then supply the exact group count with --replace-total=N.");
                    return null;
                }

                if (change.Total is { } total)
                {
                    total.Group = groups.Count + 1;
                    total.Position = changes.Count + 1;
                }

                change.Selector = selector;
                change.ExpectedMethods = methodCounts.Count == 1 ? methodCounts[0] : null;
                change.FileMethodCounts = methodCounts.Count > 1 ? methodCounts : [];
                changes.Add(change);
                index += length;
            }

            if (changes.Count == 0)
            {
                Console.Error.WriteLine(Usage);
                return null;
            }

            var group = new EditSourceGroup { Paths = paths, Changes = changes };
            groups.Add(group);

            if (index == modeIndex)
            {
                break;
            }

            index++;
        }

        return groups;
    }

    private static bool ExpandDirectories(List<string> paths)
    {
        if (paths.Count < 2 || paths.Any(path => string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['*', '?']) >= 0))
        {
            return false;
        }

        var source = paths[0];
        if (!SourceFiles.IsSource(source) || Path.IsPathRooted(source) || source.Contains(':')
            || source.StartsWith('\\') || source.Split('/', '\\').Contains(".."))
        {
            return false;
        }

        // Leave path resolution, duplicate detection and all project checks on the ordinary edit path
        paths.RemoveAt(0);
        for (var index = 0; index < paths.Count; index++)
        {
            paths[index] = Path.Join(paths[index], source);
        }

        return true;
    }

    private static int ChangeLength(IReadOnlyList<string> arguments, int index, int end)
    {
        var option = arguments[index];
        if (option == "--properties")
        {
            var next = index + 1;
            while (next < end && !arguments[next].StartsWith("--", StringComparison.Ordinal))
            {
                next++;
            }

            return next - index;
        }

        var length = option switch
        {
            "--between" => 4,
            "--add-dependency" or "--inject" when index + 2 < end && arguments[index + 2] == "--position" => 4,
            "--add-method" or "--inject" or "--add-dependency" or "--property" or "--extract" => 2,
            _ => 3,
        };
        return index + length <= end ? length : 0;
    }

    private static SourceChange? ParseTotal(IReadOnlyList<string> arguments, int index)
    {
        var option = arguments[index];
        var expected = option == "--replace-total" ? null : SourceChange.ParseCount(option["--replace-total=".Length..]);
        if (option != "--replace-total" && expected == null)
        {
            Console.Error.WriteLine("Use one positive group count, e.g. --replace-total=7.");
            return null;
        }

        return new SourceChange
        {
            Operation = EditOperation.Replace,
            Find = arguments[index + 1],
            Text = arguments[index + 2],
            Total = new ReplacementTotal { Expected = expected },
        };
    }

    private static List<int> ParseCounts(string text)
    {
        var counts = new List<int>();
        foreach (var value in text.Split(','))
        {
            if (SourceChange.ParseCount(value) is not int count)
            {
                return [];
            }

            counts.Add(count);
        }

        return counts;
    }

    private static SourceChange? ParseChange(IReadOnlyList<string> arguments, int index, int length)
    {
        if (length < 2)
        {
            var message = arguments[index] == "--between" ? "Use --between Left Right Text." : Usage;
            Console.Error.WriteLine(message);
            return null;
        }

        var option = arguments[index] == "--inject" ? "--add-dependency" : arguments[index];
        if (option is "--properties" or "--property")
        {
            if (arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                Console.Error.WriteLine(Usage);
                return null;
            }

            return new SourceChange
            {
                Operation = EditOperation.Properties,
                Properties = arguments.Skip(index + 1).Take(length - 1).ToList(),
            };
        }

        if (option == "--add-dependency" && length == 4)
        {
            if (SourceChange.ParseCount(arguments[index + 3]) is not int position)
            {
                Console.Error.WriteLine("Use --position with a positive parameter number, starting at 1.");
                return null;
            }

            return new SourceChange
            {
                Operation = EditOperation.AddDependency,
                Text = arguments[index + 1],
                DependencyPosition = position,
            };
        }

        if (option == "--between")
        {
            return new SourceChange
            {
                Operation = EditOperation.Between,
                Find = arguments[index + 1],
                End = arguments[index + 2],
                Text = arguments[index + 3],
            };
        }

        if (option == "--replace-total" || option.StartsWith("--replace-total=", StringComparison.Ordinal))
        {
            return ParseTotal(arguments, index);
        }

        var separator = option.IndexOf('=');
        var counted = separator >= 0 && option[..separator] is "--replace" or "--replace-comment";
        var counts = counted ? ParseCounts(option[(separator + 1)..]) : [];
        if (counted && counts.Count == 0)
        {
            Console.Error.WriteLine("Use a positive count per file, e.g. --replace=2 or --replace=1,2.");
            return null;
        }

        if (counted)
        {
            option = option[..separator];
        }

        var operation = option switch
        {
            "--add-method" => EditOperation.AddMethod,
            "--add-dependency" => EditOperation.AddDependency,
            "--rename" => EditOperation.Rename,
            "--extract" => EditOperation.Extract,
            "--extract-lines" => EditOperation.ExtractLines,
            "--body" => EditOperation.Body,
            _ when option.StartsWith("--", StringComparison.Ordinal) => SourceChange.ParseOperation(option[2..]),
            _ => null,
        };
        if (!operation.HasValue)
        {
            Console.Error.WriteLine(Usage);
            return null;
        }

        return new SourceChange
        {
            Operation = operation.Value,
            Find = arguments[index + 1],
            Text = arguments[index + length - 1],
            ExpectedMatches = counts.Count == 1 ? counts[0] : 1,
            FileCounts = counts.Count > 1 ? counts : [],
        };
    }
}
