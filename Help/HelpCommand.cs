namespace EditBear.Help;

public class HelpCommand(TextWriter output)
{
    public void Run()
    {
        output.WriteLine("Usage: EditBear <command>");
        output.WriteLine("  help, --help    Show this overview.");
    }
}
