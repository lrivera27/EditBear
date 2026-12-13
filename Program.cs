using EditBear.AddDependency;
using EditBear.Batch;
using EditBear.ChangeSignature;
using EditBear.CreateClasses;
using EditBear.BuildDiagnostics;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FindSymbol;
using EditBear.ImplementInterface;
using EditBear.ProjectMap;
using EditBear.Propagate;
using EditBear.Setup;

var arguments = args.ToList();
if (arguments is ["--help"] or ["setup", "--help"])
{
    Console.WriteLine("dotnet EditBear.dll setup [project-folder] --preview|--apply");
    Console.WriteLine("Configure AGENTS.md and .agents/skills/editbear. Use --preview to check the project first.");
    Console.WriteLine("Use find Name, inspect File.cs or edit File.cs --replace Old New --preview to get started.");
    return 0;
}

if (arguments.Count == 0 && !Console.IsInputRedirected && !Console.IsOutputRedirected)
{
    return new SetupCommand().Prompt();
}

if (arguments.Count == 0)
{
    Console.Error.WriteLine("""
        Choose a command. See the EditBear skill for examples.
        Inspect    map, find, references, callers, inspect, diagnostics
        Edit       edit, rename, change-calls, change-signature, add-dependency, propagate
        Generate   implement, extract-interface, extract-types, extract-enums, or supply class names
        Batch      batch edits.yaml --preview|--apply or batch --interactive
        Setup      setup [project-folder] --preview|--apply
        """);
    return 1;
}

return arguments[0] switch
{
    "map" => new ProjectMapCommand().Run(arguments),
    "setup" => new SetupCommand().Run(arguments),
    "rename" or "change-calls" or "change-signature" => new ChangeSignatureCommand().Run(arguments),
    "find" or "references" or "callers" => new FindSymbolCommand().Run(arguments),
    "inspect" => new InspectMethodCommand().Run(arguments),
    "diagnostics" => new DiagnosticsCommand().Run(arguments),
    "edit" => new EditSourceCommand().Run(arguments),
    "propagate" => new PropagateCommand().Run(arguments),
    "add-dependency" or "inject" => new AddDependencyCommand().Run(arguments),
    "extract-interface" => new ExtractInterfaceCommand().Run(arguments),
    "implement" => new ImplementInterfaceCommand().Run(arguments),
    "extract-enums" => new ExtractEnumsCommand().Run(arguments),
    "extract-types" => new ExtractTypesCommand().Run(arguments),
    "batch" => new BatchCommand().Run(arguments),
    _ => new CreateClassesCommand().Run(arguments),
};
