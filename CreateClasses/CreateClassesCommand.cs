namespace EditBear.CreateClasses;

internal class CreateClassesCommand
{
    public int Run(IReadOnlyList<string> arguments)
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
                    return 1;
                default:
                    classNames.Add(argument);
                    break;
            }
        }

        var request = new CreateClassesRequest
        {
            ClassNames = classNames,
            Accessibility = accessibility,
            Modifier = modifier,
        };
        var useCase = new CreateClassesUseCase();
        var result = useCase.Execute(request);
        if (!result.Succeeded)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        var separator = Environment.NewLine + Environment.NewLine;
        Console.WriteLine(string.Join(separator, result.Classes));
        return 0;
    }
}
