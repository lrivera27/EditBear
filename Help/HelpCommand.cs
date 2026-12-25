using EditBear.Discovery;

namespace EditBear.Help;

public class HelpCommand(TextWriter output, TextWriter error)
{
    internal const string Name = "help";
    internal const string Flag = "--help";
    private const int Success = 0;
    private const int MissingCommand = 1;

    public int Run(List<string> arguments)
    {
        if (arguments.Count == 0)
        {
            WriteOverview(error);
            return MissingCommand;
        }

        switch (arguments)
        {
            case [DiscoveryCommand.MapName, Flag] or [Name or Flag, DiscoveryCommand.MapName]:
                WriteMapHelp(examplesOnly: arguments[0] == Flag);
                break;
            case [DiscoveryCommand.FocusName, Flag] or [Name or Flag, DiscoveryCommand.FocusName]:
                WriteFocusHelp(examplesOnly: arguments[0] == Flag);
                break;
            default:
                WriteOverview(output);
                break;
        }

        return Success;
    }

    private void WriteFocusHelp(bool examplesOnly)
    {
        output.WriteLine("focus SaveOrder OrderStore 'price <'");
        output.WriteLine("focus GetTotal --root src");
        output.WriteLine("Get-Content -Raw issue.txt | dotnet $cli focus --task");
        if (examplesOnly)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("Find C# and VB implementation and test excerpts using 1 to 8 short literals.");
        output.WriteLine("Use --root to limit the search or pipe up to 8192 characters to --task.");
        output.WriteLine("Results are ranked samples. Unsupported encodings are skipped with a warning.");
    }

    private void WriteMapHelp(bool examplesOnly)
    {
        output.WriteLine("map [directory]");
        if (examplesOnly)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine("List .csproj and .vbproj files and declared project and package references.");
        output.WriteLine("Imports and conditions are not evaluated. Build folders and nested checkouts are skipped.");
    }

    private void WriteOverview(TextWriter writer)
    {
        writer.WriteLine("Usage: EditBear <command>");
        writer.WriteLine("  find <name> <file.cs>    Locate class declarations.");
        writer.WriteLine("  map [directory]    List projects and declared references.");
        writer.WriteLine("  focus <terms> [--root directory]    Show relevant source and test excerpts.");
        writer.WriteLine("  focus --task [--root directory]    Read a task from stdin.");
        writer.WriteLine("  help, --help    Show this overview.");
    }
}
