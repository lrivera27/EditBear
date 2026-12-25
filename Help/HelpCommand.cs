namespace EditBear.Help;

public class HelpCommand(TextWriter output, TextWriter error)
{
    private const int Success = 0;
    private const int MissingCommand = 1;

    public int Run(List<string> arguments)
    {
        if (arguments.Count == 0)
        {
            WriteOverview(error);
            return MissingCommand;
        }

        WriteOverview(output);
        return Success;
    }

    private static void WriteOverview(TextWriter writer)
    {
        writer.WriteLine("Usage: EditBear <command>");
        writer.WriteLine("  find <name> <file.cs>    Locate class declarations.");
        writer.WriteLine("  help, --help    Show this overview.");
    }
}
