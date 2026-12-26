namespace EditBear.Help;

public class HelpCommand(TextWriter output, TextWriter error)
{
    private readonly CommandHelp commands = new();
    private readonly EditHelp edits = new();

    public int Run(List<string> arguments)
    {
        try
        {
            return Dispatch(arguments);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Dispatch(List<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return Fail(CommandHelp.Overview);
        }

        var first = arguments[0];
        if (first == "install" && !arguments.Contains("--help"))
        {
            return Fail("Use install --help for build and installation instructions.");
        }

        if (arguments is ["help" or "--help"] or ["help", "--help"])
        {
            output.WriteLine(CommandHelp.Overview.ReplaceLineEndings());
            return 0;
        }

        if (arguments is ["edit", "--help", _, ..])
        {
            return ShowEdits(arguments[2..]);
        }

        if (first is "help" or "--help" && arguments[1] != "--help")
        {
            return ShowLeadingHelp(arguments[1..], first == "help");
        }

        return ShowCommands([first], details: true);
    }

    private int ShowLeadingHelp(List<string> topics, bool details)
    {
        if (topics is ["edit", var second, ..] && commands.Find(second) == null)
        {
            return ShowEdits(topics[1..]);
        }

        return ShowCommands(topics, details);
    }

    private int ShowCommands(List<string> names, bool details)
    {
        var sections = new List<string>();
        foreach (var name in names.Distinct())
        {
            var topic = commands.Find(name);
            if (topic == null)
            {
                return Fail($"Unknown command '{name}'. Use --help.");
            }

            sections.Add(topic.Examples);
            if (!details)
            {
                continue;
            }

            if (name == "edit")
            {
                sections.Add(EditHelp.Topics);
                continue;
            }

            if (topic.Details.Length > 0)
            {
                sections.Add(topic.Details);
            }
        }

        var separator = details ? Environment.NewLine + Environment.NewLine : Environment.NewLine;
        var text = string.Join(separator, sections).ReplaceLineEndings();
        output.WriteLine(text);
        return 0;
    }

    private int ShowEdits(List<string> options)
    {
        var sections = new List<string>();
        foreach (var option in options)
        {
            var section = edits.Resolve(option);
            if (section == null)
            {
                return Fail($"Unknown edit operation '{option}'. {EditHelp.Topics}");
            }

            sections.Add(section);
        }

        var text = string.Join(Environment.NewLine, sections.Distinct()).ReplaceLineEndings();
        output.WriteLine(text);
        return 0;
    }

    private int Fail(string message)
    {
        var text = message.ReplaceLineEndings();
        error.WriteLine(text);
        return 1;
    }
}
