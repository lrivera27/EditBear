namespace EditBear.Help;

internal class CommandReference
{
    private readonly Dictionary<string, List<string>> _commands = [];
    private readonly Dictionary<string, List<string>> _editOptions = [];
    private readonly HashSet<string> _sharedCommands = [];

    public IEnumerable<string> EditTopics => _editOptions.Keys;

    public static CommandReference? Read()
    {
        using var stream = typeof(CommandReference).Assembly.GetManifestResourceStream("commands.txt");
        if (stream == null)
        {
            return null;
        }

        var reference = new CommandReference();
        using var reader = new StreamReader(stream);
        List<string>? command = null;
        List<string>? option = null;
        var edit = false;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var names = line[3..].Split(' ').ToList();
                command = reference.AddCommand(names);
                edit = names.Contains("edit");
                option = null;
                continue;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                var names = line[4..].Split(' ').ToList();
                option = edit ? Section(reference._editOptions, names) : null;
                continue;
            }

            command?.Add(line);
            option?.Add(line);
        }

        return reference;
    }

    private static List<string> Section(Dictionary<string, List<string>> index, List<string> names)
    {
        var lines = new List<string>();
        foreach (var name in names)
        {
            index.Add(name, lines);
        }

        return lines;
    }

    private List<string> AddCommand(List<string> names)
    {
        if (names.Count > 1)
        {
            _sharedCommands.UnionWith(names);
        }

        return Section(_commands, names);
    }

    public IEnumerable<string>? Command(string topic, bool examplesOnly)
    {
        var lines = _commands.GetValueOrDefault(topic);
        if (lines == null || !examplesOnly)
        {
            return lines;
        }

        // The opening paragraph holds examples and immediate-write warnings
        var opening = lines.TakeWhile(line => line.Length > 0);
        return _sharedCommands.Contains(topic)
            ? opening.Where(line => line.StartsWith(topic + " ", StringComparison.Ordinal))
            : opening;
    }

    public List<string>? EditOption(string topic)
    {
        var name = topic.TrimStart('-');
        var separator = name.IndexOf('=');
        if (separator > 0 && name[..separator] is "in" or "replace" or "replace-comment" or "replace-total")
        {
            name = name[..separator];
        }

        return _editOptions.GetValueOrDefault(name);
    }

    public bool AreEditOptions(List<string> topics)
    {
        // Standalone commands keep precedence in --help edit rename
        return topics.All(topic => !_commands.ContainsKey(topic) && EditOption(topic) != null);
    }
}
