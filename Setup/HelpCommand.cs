namespace EditBear.Setup;

internal class HelpCommand
{
    public int Run(string topic, string? operation = null)
    {
        using var stream = typeof(HelpCommand).Assembly.GetManifestResourceStream("commands.txt");
        if (stream is null)
        {
            Console.Error.WriteLine("Missing command reference.");
            return 1;
        }

        using var reader = new StreamReader(stream);
        var inTopic = false;
        var found = false;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (inTopic)
                {
                    break;
                }

                inTopic = line[3..].Split(' ').Contains(topic);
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

                found = line[4..].Split(' ').Contains(operation.TrimStart('-'));
                continue;
            }

            if (found)
            {
                Console.WriteLine(line);
            }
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
