using EditBear.AddDependency;
using EditBear.Batch;
using EditBear.ChangeSignature;
using EditBear.CreateClasses;
using EditBear.BuildDiagnostics;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractInterface;
using EditBear.ExtractTypes;
using EditBear.FindSymbol;
using EditBear.ImplementInterface;
using EditBear.InspectSource;
using EditBear.MoveMethod;
using EditBear.ProjectMap;
using EditBear.Propagate;
using EditBear.Setup;

var arguments = args.ToList();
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
        Inspect    map, find, definitions, references, callers, inspect, diagnostics
        Edit       edit, move-method, rename, change-calls, change-signature, add-dependency, propagate
        Generate   implement, extract-interface, extract-types, extract-enums, or supply class names
        Batch      batch edits.yaml --preview|--apply or batch --interactive
        Setup      setup [project-folder] --preview|--apply
        """);
    return missingCommand ? 1 : 0;
}

return arguments[0] switch
{
    "map" => new ProjectMapCommand().Run(arguments),
    "setup" => new SetupCommand().Run(arguments),
    "rename" or "change-calls" or "change-signature" => new ChangeSignatureCommand().Run(arguments),
    "find" or "definitions" or "references" or "callers" => new FindSymbolCommand().Run(arguments),
    "inspect" => new InspectMethodCommand().Run(arguments),
    "diagnostics" => new DiagnosticsCommand().Run(arguments),
    "edit" => new EditSourceCommand().Run(arguments),
    "move-method" => new MoveMethodCommand().Run(arguments),
    "propagate" => new PropagateCommand().Run(arguments),
    "add-dependency" or "inject" => new AddDependencyCommand().Run(arguments),
    "extract-interface" => new ExtractInterfaceCommand().Run(arguments),
    "implement" => new ImplementInterfaceCommand().Run(arguments),
    "extract-enums" => new ExtractEnumsCommand().Run(arguments),
    "extract-types" => new ExtractTypesCommand().Run(arguments),
    "batch" => new BatchCommand().Run(arguments),
    _ => new CreateClassesCommand().Run(arguments),
};
