namespace EditBear.Help;

public class ResolveHelpUseCase(CommandHelp commands, EditHelp edits) : IUseCase<List<string>, string>
{
    public Result<string> Execute(List<string> topics)
    {
        // An empty invocation sends the overview to stderr
        if (topics.Count == 0)
            return new Result<string>.Failure(CommandHelp.Overview);

        if (topics[0] == "install" && !topics.Contains("--help"))
            return new Result<string>.Failure("Use install --help for build and installation instructions.");

        if (topics is ["help" or "--help"] or ["help", "--help"])
            return new Result<string>.Success(CommandHelp.Overview);

        // Resolve edit options separately from command examples and details
        if (topics is ["edit", "--help", _, ..])
            return EditOptions(topics[2..]);

        if (topics is ["help" or "--help", not "--help", ..])
            return LeadingHelp(topics[1..], topics[0] == "help");

        // A trailing --help requests full details for the leading command
        return Commands([topics[0]], details: true);
    }

    private Result<string> LeadingHelp(List<string> topics, bool details)
    {
        if (topics is ["edit", var second, ..] && commands.Find(second) == null)
            return EditOptions(topics[1..]);

        return Commands(topics, details);
    }

    private Result<string> Commands(List<string> names, bool details)
    {
        var sections = new List<string>();

        foreach (var name in names.Distinct())
        {
            var topic = commands.Find(name);

            if (topic == null)
                return new Result<string>.Failure($"Unknown command '{name}'. Use --help.");

            sections.Add(topic.Examples);

            if (!details)
                continue;

            var description = name == "edit" ? EditHelp.Topics : topic.Details;

            if (description.Length > 0)
                sections.Add(description);
        }

        var separator = details ? Environment.NewLine + Environment.NewLine : Environment.NewLine;
        var text = string.Join(separator, sections);

        return new Result<string>.Success(text);
    }

    private Result<string> EditOptions(List<string> options)
    {
        var sections = new List<string>();

        foreach (var option in options)
        {
            var section = edits.Resolve(option);

            if (section == null)
                return new Result<string>.Failure($"Unknown edit operation '{option}'. {EditHelp.Topics}");

            sections.Add(section);
        }

        var distinct = sections.Distinct();
        var text = string.Join(Environment.NewLine, distinct);

        return new Result<string>.Success(text);
    }
}
