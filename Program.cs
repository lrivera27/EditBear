using EditBear.Batch;
using EditBear.CreateClasses;
using EditBear.ExtractEnums;

var arguments = args.ToList();
if (arguments.Count == 0)
{
    Console.Error.WriteLine("Run dotnet run -- FirstClass [NextClass ...] to preview a batch of C# classes.");
    Console.Error.WriteLine("Run dotnet run -- extract-enums Source.cs FirstEnum [NextEnum ...] to move enums.");
    Console.Error.WriteLine("Run dotnet run -- batch edits.yaml --preview or --apply to run a YAML batch.");
    Console.Error.WriteLine("Select visibility with --internal or --public and a modifier with --plain, --sealed, --abstract, or --static.");
    return 1;
}

return arguments[0] switch
{
    "extract-enums" => new ExtractEnumsCommand().Run(arguments),
    "batch" => new BatchCommand().Run(arguments),
    _ => new CreateClassesCommand().Run(arguments),
};
