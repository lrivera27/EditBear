using EditBear.Batch;
using EditBear.CreateClasses;
using EditBear.BuildDiagnostics;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FindSymbol;
using EditBear.ImplementInterface;
using EditBear.InspectSource;
using EditBear.MoveMethod;
using EditBear.ProjectMap;
using EditBear.Propagate;
using EditBear.Refactor;
using EditBear.Reporting;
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

if (arguments.Count == 0 && !Console.IsInputRedirected && !Console.IsOutputRedirected)
{
    return new SetupCommand().Prompt();
}

if (arguments.Count == 0 || arguments is ["--help"])
{
    var missingCommand = arguments.Count == 0;
    var output = missingCommand ? Console.Error : Console.Out;
    output.WriteLine("""
        Use --help COMMAND ... for examples or COMMAND --help for details.
        Prefix a write command with --summary for a timed, shareable result.
        Add --reference Library.dll before a semantic command for local metadata.
        Inspect    map, find, definitions, references, callers, inspect, diagnostics
        Edit       edit, refactor, move-method, rename, change-calls, change-signature, add-dependency, propagate
        Generate   implement, extract-interface, extract-types, extract-enums, or supply class names
        Batch      batch edits.yaml --preview|--apply or batch --interactive
        Setup      setup [project-folder] --preview|--apply
        """);
    return missingCommand ? 1 : 0;
}

var summary = includeSummary && arguments[^1] != "--preview" ? new WriteSummary() : null;
return arguments[0] switch
{
    "map" => new ProjectMapCommand().Run(arguments),
    "setup" => new SetupCommand().Run(arguments, summary),
    "refactor" or "rename" or "change-signature" or "change-calls" or "add-dependency" or "inject" or "extract-interface"
        => new RefactorCommand().Run(arguments, summary, references),
    "find" or "definitions" or "references" or "callers" => new FindSymbolCommand().Run(arguments, references),
    "inspect" => new InspectMethodCommand().Run(arguments),
    "diagnostics" => new DiagnosticsCommand().Run(arguments),
    "edit" => new EditSourceCommand().Run(arguments, summary, references),
    "move-method" => new MoveMethodCommand().Run(arguments, summary),
    "propagate" => new PropagateCommand().Run(arguments, summary),
    "implement" => new ImplementInterfaceCommand().Run(arguments, summary),
    "extract-enums" => new ExtractEnumsCommand().Run(arguments, summary),
    "extract-types" => new ExtractTypesCommand().Run(arguments, summary),
    "batch" => new BatchCommand().Run(arguments, summary),
    _ => new CreateClassesCommand().Run(arguments),
};
