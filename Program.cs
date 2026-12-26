using System.Text;
using EditBear.Setup;
using EditBear.Diagnostics;
using EditBear.Editing;
using EditBear.Movement;
using EditBear.Discovery;
using EditBear.Help;
using EditBear.Generation;
using EditBear.Refactoring;
using EditBear.Writing;

namespace EditBear;

internal class Program
{
    private const string SummaryFlag = "--summary";
    private const string ReferenceFlag = "--reference";

    public static int Main(string[] args)
    {
        // Match piped input and output to the CLI's UTF-8 file conventions
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        if (Console.IsInputRedirected)
            Console.InputEncoding = utf8;

        if (Console.IsOutputRedirected || Console.IsErrorRedirected)
            Console.OutputEncoding = utf8;

        // Consume global flags before selecting the command
        var arguments = args.ToList();

        if (arguments is [SummaryFlag] or [SummaryFlag, "--help"])
            arguments = ["help", SummaryFlag];

        var summary = arguments is [SummaryFlag, ..];

        if (summary)
            arguments.RemoveAt(0);

        var references = new List<string>();

        while (arguments is [ReferenceFlag, var path, _, ..])
        {
            references.Add(path);
            arguments.RemoveRange(0, 2);
        }

        // Edit and inspect may use a literal --help as an argument
        var helpCommandLine = arguments is [] or ["help" or "--help" or "install", ..] or [_, "--help", ..];
        var helpOption = arguments is [not ("inspect" or "edit"), ..] && arguments.Contains("--help");

        if (helpCommandLine || helpOption)
        {
            var commands = new CommandHelp();
            var edits = new EditHelp();
            var resolveHelp = new ResolveHelpUseCase(commands, edits);
            var helpCommand = new HelpCommand(resolveHelp, Console.Out, Console.Error);

            return helpCommand.Run(arguments);
        }

        if (arguments[0] == "setup")
        {
            var factory = new SetupFactory();
            var setup = factory.Create(Console.Out, Console.Error, summary);

            return setup.Run(arguments);
        }

        if (arguments[0] == "diagnostics")
        {
            var build = new ReportBuildUseCase();
            var tests = new ReportTestsUseCase();
            var diagnostics = new DiagnosticsCommand(Console.In, Console.Out, Console.Error, build, tests);

            return diagnostics.Run(arguments);
        }

        if (arguments[0] == "edit")
        {
            var factory = new EditingFactory();
            var editing = factory.Create(Console.Out, Console.Error, references, summary);

            return editing.Run(arguments);
        }

        if (arguments[0] is "move-type" or "move-method" or "move-tests" or "move-file" or "delete-files")
        {
            var factory = new MovementFactory();
            var movement = factory.Create(summary, references, Console.Out, Console.Error);

            return movement.Run(arguments);
        }

        if (arguments[0] is "inspect" or DiscoveryCommand.CallersName or DiscoveryCommand.ReferencesName or DiscoveryCommand.DefinitionName
            or DiscoveryCommand.DefinitionsName or DiscoveryCommand.FindName or DiscoveryCommand.FocusName or DiscoveryCommand.MapName)
        {
            var input = Console.IsInputRedirected ? Console.In : null;
            var factory = new DiscoveryCommandFactory();
            var discoveryCommand = factory.Create(input, Console.Out, Console.Error, references);

            return discoveryCommand.Run(arguments);
        }

        if (arguments[0] is "rename" or "add-using" or "refactor" or "change-signature" or "change-calls"
            or "propagate" or "add-dependency" or "inject" or "extract-interface")
        {
            var writer = new SourceWriter();
            var factory = new RefactoringFactory();
            var refactoring = factory.Create(Console.In, Console.Out, Console.Error, references, summary, writer);

            return refactoring.Run(arguments);
        }

        var generationFactory = new GenerationFactory();
        var generation = generationFactory.Create(summary, references, Console.Out, Console.Error);

        return generation.Run(arguments);
    }
}
