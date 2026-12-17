namespace EditBear.CreateClasses;

internal class CreateClassesCommand(CreateClassesUseCase createClasses)
{
    public int Run(IReadOnlyList<string> arguments)
    {
        var request = Parse(arguments);
        if (request == null)
        {
            return 1;
        }

        var result = createClasses.Execute(request);
        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        var separator = Environment.NewLine + Environment.NewLine;
        Console.WriteLine(string.Join(separator, result.Classes));
        return 0;
    }

    internal static List<ClassDefinition>? Parse(IReadOnlyList<string> arguments)
    {
        var accessibility = ClassDefinition.DefaultAccessibility;
        var modifier = ClassDefinition.DefaultModifier;
        var classNames = new List<string>();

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
                case var option when option.StartsWith("--", StringComparison.Ordinal):
                    Console.Error.WriteLine($"Unknown class option '{option}'.");
                    return null;
                default:
                    classNames.Add(argument);
                    break;
            }
        }

        return classNames.Select(name => new ClassDefinition
        {
            Name = name,
            Accessibility = accessibility,
            Modifier = modifier,
        }).ToList();
    }
}
