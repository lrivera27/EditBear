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

if (string.Equals(arguments[0], "extract-enums", StringComparison.Ordinal))
{
    return RunEnumExtraction(arguments);
}

if (string.Equals(arguments[0], "batch", StringComparison.Ordinal))
{
    return new BatchCommand().Run(arguments);
}

var request = ParseClassDefinitions(arguments);
if (request.Error.Length > 0)
{
    Console.Error.WriteLine(request.Error);
    return 1;
}

var createClasses = new CreateClassesUseCase();
var result = createClasses.Execute(request.Definitions);
if (!result.Succeeded)
{
    Console.Error.WriteLine(result.Error);
    return 1;
}

var separator = Environment.NewLine + Environment.NewLine;
var preview = string.Join(separator, result.Classes);
Console.WriteLine(preview);
return 0;

static ParseClassDefinitionsResult ParseClassDefinitions(IReadOnlyList<string> arguments)
{
    var accessibility = ClassDefinition.DefaultAccessibility;
    var modifier = ClassDefinition.DefaultModifier;
    var names = new List<string>();

    foreach (var argument in arguments)
    {
        switch (argument)
        {
            case "--internal":
                accessibility = ClassAccessibility.Internal;
                break;
            case "--public":
                accessibility = ClassAccessibility.Public;
                break;
            case "--plain":
                modifier = ClassModifier.None;
                break;
            case "--sealed":
                modifier = ClassModifier.Sealed;
                break;
            case "--abstract":
                modifier = ClassModifier.Abstract;
                break;
            case "--static":
                modifier = ClassModifier.Static;
                break;
            default:
                if (argument.StartsWith("--", StringComparison.Ordinal))
                {
                    return new ParseClassDefinitionsResult
                    {
                        Error = $"Unknown class option '{argument}'.",
                    };
                }

                names.Add(argument);
                break;
        }
    }

    var definitions = names.Select(name => new ClassDefinition
    {
        Name = name,
        Accessibility = accessibility,
        Modifier = modifier,
    }).ToList();
    return new ParseClassDefinitionsResult
    {
        Definitions = definitions,
    };
}


static int RunEnumExtraction(IReadOnlyList<string> arguments)
{
    if (arguments.Count < 3)
    {
        Console.Error.WriteLine("Run dotnet run -- extract-enums Source.cs FirstEnum [NextEnum ...].");
        return 1;
    }

    var enumNames = arguments.Skip(2).ToList();
    var request = new ExtractEnumsRequest
    {
        SourcePath = arguments[1],
        EnumNames = enumNames,
    };

    var useCase = new ExtractEnumsUseCase();
    var result = useCase.Execute(request);
    if (!result.Succeeded)
    {
        Console.Error.WriteLine(result.Error);
        return 1;
    }

    foreach (var file in result.FilePaths)
    {
        Console.WriteLine(file);
    }

    return 0;
}
