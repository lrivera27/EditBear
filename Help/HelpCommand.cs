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

    public int Run(List<string> topics, bool examplesOnly = false)
    {
        var reference = CommandReference.Read();
        if (reference == null)
        {
            Console.Error.WriteLine("Missing command reference.");
            return 1;
        }

        if (topics is ["edit", .. { Count: > 0 } options] && (!examplesOnly || reference.AreEditOptions(options)))
        {
            return ShowEditOptions(reference, options);
        }

        foreach (var topic in topics.Distinct())
        {
            var lines = reference.Command(topic, examplesOnly);
            if (lines == null)
            {
                Console.Error.WriteLine("Unknown command. Use --help to list commands.");
                return 1;
            }

            Write(lines);
        }

        return 0;
    }

    private static int ShowEditOptions(CommandReference reference, List<string> topics)
    {
        // Validate the whole request before printing. Aliases point to the same section
        var selected = new List<List<string>>();
        foreach (var topic in topics)
        {
            var section = reference.EditOption(topic);
            if (section == null)
            {
                Console.Error.WriteLine("Unknown edit operation. Use edit --help with one or more of these names");
                Console.Error.WriteLine(string.Join(" ", reference.EditTopics));
                return 1;
            }

            selected.Add(section);
        }

        foreach (var section in selected.Distinct())
        {
            Write(section);
        }

        return 0;
    }

    private static void Write(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            Console.WriteLine(line);
        }
    }
}
