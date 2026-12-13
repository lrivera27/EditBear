using EditBear.Batch;
using EditBear.ChangeSignature;
using EditBear.CreateClasses;
using EditBear.BuildDiagnostics;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FindSymbol;
using EditBear.ImplementInterface;
using EditBear.Inject;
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
    Console.Error.WriteLine("Run dotnet EditBear.dll setup [project-folder] --preview or --apply to configure local agent instructions.");
    Console.Error.WriteLine("Run dotnet run -- FirstClass [NextClass ...] to preview a batch of C# classes.");
    Console.Error.WriteLine("Run change-signature 'Type.Method(int)' --add 'bool flag' --argument false [--root Directory] --preview|--apply.");
    Console.Error.WriteLine("Run rename Service.Load Fetch or change-calls 'Service.Load(int)' --argument 1 --replace 25 50 [--root Directory] --preview|--apply.");
    Console.Error.WriteLine("Run inject Service IClock --argument clock [--root Directory] --preview|--apply.");
    Console.Error.WriteLine("Run propagate 'string Title' Model.cs Dto.cs --map Mapper.cs or extract-interface Model.cs IModel.cs --preview|--apply.");
    Console.Error.WriteLine("Run map [directory] for C# and VB project and package references.");
    Console.Error.WriteLine("Run find|references|callers Name [directory|file] for C# and VB name candidates.");
    Console.Error.WriteLine("Run dotnet run -- inspect File.cs|File.vb [MethodName] for an outline or one method.");
    Console.Error.WriteLine("Run dotnet run -- edit File.cs [File.vb ...] --replace[=count]|--before|--after Find Text or --between Start End Text or --body MethodName Code or --properties 'Type Name' ... or --add-method Code or --inject Type or --in Method --replace Find Text|--rename Old New|--extract Name [--next File ... changes] --preview or --apply.");
    Console.Error.WriteLine("Run dotnet run -- implement IModel.cs Model.cs [Other.vb ...] [--constructor] --preview, --apply or --verify.");
    Console.Error.WriteLine("Run dotnet run -- extract-enums Source.cs FirstEnum [NextEnum ...] to move enums.");
    Console.Error.WriteLine("Run dotnet run -- extract-types Source.cs Type [Type ...] [Source.cs Type ...] --preview or --apply to move classes and records.");
    Console.Error.WriteLine("Run dotnet run -- extract-types --all Source.cs [Source.cs ...] --preview or --apply to split files by type.");
    Console.Error.WriteLine("Run dotnet run -- batch edits.yaml --preview or --apply to run a YAML batch.");
    Console.Error.WriteLine("Run dotnet run -- batch --interactive to preview YAML as you type. Use :complete in edit steps, :apply or :reset.");
    Console.Error.WriteLine("Pipe build output to diagnostics for distinct errors and warnings.");
    Console.Error.WriteLine("Select visibility with --internal or --public and a modifier with --plain, --sealed, --abstract, or --static.");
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
    "inject" => new InjectCommand().Run(arguments),
    "extract-interface" => new ExtractInterfaceCommand().Run(arguments),
    "implement" => new ImplementInterfaceCommand().Run(arguments),
    "extract-enums" => new ExtractEnumsCommand().Run(arguments),
    "extract-types" => new ExtractTypesCommand().Run(arguments),
    "batch" => new BatchCommand().Run(arguments),
    _ => new CreateClassesCommand().Run(arguments),
};
