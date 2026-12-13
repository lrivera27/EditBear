namespace EditBear.Setup;

internal class HelpCommand
{
    public int Run(string topic)
    {
        using var stream = typeof(HelpCommand).Assembly.GetManifestResourceStream("commands.txt");
        if (stream is null)
        {
            Console.Error.WriteLine("Missing command reference.");
            return 1;
        }

        using var reader = new StreamReader(stream);
        var found = false;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (found)
                {
                    break;
                }

                found = line[3..].Split(' ').Contains(topic);
                continue;
            }

            if (found)
            {
                Console.WriteLine(line);
            }
        }

        if (!found)
        {
            Console.Error.WriteLine("Unknown command. Use --help to list commands.");
            return 1;
        }

        return 0;
    }
}
