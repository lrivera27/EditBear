namespace EditBear.Help;

internal class HelpCommand
{
    public int Overview(bool missingCommand)
    {
        var output = missingCommand ? Console.Error : Console.Out;
        var overview = """
            Use --help COMMAND ... for examples or COMMAND --help for details.
            Prefix a write command with --summary for a timed, shareable result.
            Add --reference Library.dll before a semantic command for local metadata.
            Inspect    map, find, definition, definitions, references, callers, focus, inspect, diagnostics
            Edit       edit, add-using, refactor, move-method, move-tests, rename, change-calls, change-signature, add-dependency, propagate
            Generate   implement, extract-interface, extract-types, extract-enums, or supply class names
            Files      create-classes, create-service, move-file, move-type, delete-files (permanent). Preview with --preview.
            Shared     add-dependency Reader Writer --shared Config --create --context --apply
            Forward    change-signature Job.Load --thread token --from CancellationToken.None --preview
            Group      --next for lookups and edits, --then for C# refactors
            Patterns   callers 'Api.Get*' --count or rename 'Api.Get*' 'Fetch*' --expect 8 --preview
            Setup      install --help for Claude Code, setup [project-folder] --preview|--apply for .agents
            """.ReplaceLineEndings();
        output.WriteLine(overview);
        return missingCommand ? 1 : 0;
    }

    public int RunExamples(List<string> topics)
    {
        if (topics is ["edit", var option] && IsEditOption(option))
        {
            return Run("edit", option);
        }

        foreach (var topic in topics.Distinct())
        {
            if (Run(topic, examplesOnly: true) != 0)
            {
                return 1;
            }
        }

        return 0;
    }

    private static bool IsEditOption(string topic)
    {
        using var stream = typeof(HelpCommand).Assembly.GetManifestResourceStream("commands.txt");
        if (stream == null)
        {
            return false;
        }

        // Names such as rename are also standalone commands. Preserve multi-command examples.
        var option = topic.TrimStart('-');
        var found = false;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal) && line[3..].Split(' ').Contains(topic))
            {
                return false;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal) && line[4..].Split(' ').Contains(option))
            {
                found = true;
            }
        }

        return found;
    }

    public int Run(string topic, string? operation = null, bool examplesOnly = false)
    {
        using var stream = typeof(HelpCommand).Assembly.GetManifestResourceStream("commands.txt");
        if (stream is null)
        {
            Console.Error.WriteLine("Missing command reference.");
            return 1;
        }

        using var reader = new StreamReader(stream);
        var inTopic = false;
        var sharedTopic = false;
        var found = false;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (inTopic)
                {
                    break;
                }

                var commands = line[3..].Split(' ');
                inTopic = commands.Contains(topic);
                sharedTopic = commands.Length > 1;
                found = inTopic && operation == null;
                continue;
            }

            if (inTopic && line.StartsWith("### ", StringComparison.Ordinal))
            {
                if (operation == null)
                {
                    continue;
                }

                if (found)
                {
                    break;
                }

                var option = operation.TrimStart('-');
                found = line[4..].Split(' ').Contains(option);
                continue;
            }

            if (!found)
            {
                continue;
            }

            // The opening paragraph holds examples and immediate-write warnings
            if (examplesOnly && line.Length == 0)
            {
                break;
            }

            if (examplesOnly && sharedTopic && !line.StartsWith(topic + " ", StringComparison.Ordinal))
            {
                continue;
            }

            Console.WriteLine(line);
        }

        if (!found)
        {
            Console.Error.WriteLine(operation == null
                ? "Unknown command. Use --help to list commands."
                : "Unknown edit operation. Use edit --help.");
            return 1;
        }

        return 0;
    }
}
