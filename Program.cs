using EditBear.AddUsing;
using EditBear.CreateClasses;
using EditBear.CreateService;
using EditBear.BuildDiagnostics;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FindSymbol;
using EditBear.Focus;
using EditBear.Help;
using EditBear.ImplementInterface;
using EditBear.InspectSource;
using EditBear.ManageFiles;
using EditBear.MoveMethod;
using EditBear.MoveType;
using EditBear.ProjectMap;
using EditBear.Propagate;
using EditBear.Refactor;
using EditBear.Reporting;
using EditBear.ResolveSymbol;
using EditBear.Setup;

var arguments = args.ToList();
var includeSummary = arguments is ["--summary", ..];
if (includeSummary)
{
    // Redirected Windows processes may otherwise encode the bear as two question marks
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    if (arguments.Count == 1 || arguments is [_, "--help"])
    {
        return new HelpCommand().Run("--summary");
    }

    arguments.RemoveAt(0);
}

var references = new List<string>();
while (arguments is ["--reference", var path, _, ..])
{
    references.Add(path);
    arguments.RemoveRange(0, 2);
}

if (arguments is ["edit", "--help", var operation])
{
    return new HelpCommand().Run("edit", operation);
}

if (arguments is ["help", "--help"] or ["help"] or ["--help"] || arguments.Count == 0)
{
    return new HelpCommand().Overview(missingCommand: arguments.Count == 0);
}

if (arguments is ["help", var command])
{
    return new HelpCommand().Run(command);
}

if (arguments is ["--help", _, ..])
{
    return new HelpCommand().RunExamples(arguments[1..]);
}

// Edit operands and inspect search text can literally be "--help"
if (arguments is [var topic, .., "--help"] &&
    (arguments.Count == 2 || topic is not ("edit" or "inspect")))
{
    return new HelpCommand().Run(topic);
}

if (arguments is ["install", ..])
{
    Console.Error.WriteLine("Use install --help for Claude Code build instructions. No files installed.");
    return 1;
}

var summary = includeSummary && arguments[^1] != "--preview" ? new WriteSummary() : null;
switch (arguments[0])
{
    case "map":
        var inspectProjects = new InspectProjectsUseCase();
        return new ProjectMapCommand(inspectProjects).Run(arguments);
    case "setup":
        var setup = new SetupProjectUseCase();
        return new SetupCommand(setup).Run(arguments, summary);
    case "refactor" or "rename" or "change-signature" or "change-calls" or "add-dependency" or "inject" or "extract-interface":
        return RefactorCommand.Create().Run(arguments, summary, references);
    case "definition":
        var definition = new DefinitionUseCase();
        return new DefinitionCommand(definition).Run(arguments, references);
    case "find" or "definitions" or "references" or "callers":
        return FindSymbolCommand.Create().Run(arguments, references);
    case "focus":
        var focus = new FocusUseCase();
        return new FocusCommand(focus).Run(arguments);
    case "inspect":
        var inspect = new InspectSourceUseCase();
        return new InspectMethodCommand(inspect).Run(arguments);
    case "diagnostics":
        var summarizeBuild = new SummarizeBuildUseCase();
        return new DiagnosticsCommand(summarizeBuild).Run(arguments);
    case "add-using":
        return AddUsingCommand.Create().Run(arguments, summary, references);
    case "edit":
        return EditSourceCommand.Create().Run(arguments, summary, references);
    case "delete-files" or "move-file":
        return SourceFileCommand.Create().Run(arguments, summary);
    case "move-type":
        return MoveTypeCommand.Create().Run(arguments, summary, references);
    case "move-method" or "move-tests":
        return MoveMethodCommand.Create().Run(arguments, summary);
    case "propagate":
        return PropagateCommand.Create().Run(arguments, summary, references);
    case "implement":
        return ImplementInterfaceCommand.Create().Run(arguments, summary);
    case "create-service":
        return CreateServiceCommand.Create().Run(arguments, summary, references);
    case "create-classes":
        return CreateClassFilesCommand.Create().Run(arguments, summary);
    case "extract-enums":
        return ExtractEnumsCommand.Create().Run(arguments, summary);
    case "extract-types":
        return ExtractTypesCommand.Create().Run(arguments, summary);
    default:
        var createClasses = new CreateClassesUseCase();
        return new CreateClassesCommand(createClasses).Run(arguments);
}
