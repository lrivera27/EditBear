using System.Text.RegularExpressions;

namespace EditBear.CreateClasses;

public class CreateClassesUseCase
{
    public CreateClassesResult Execute(CreateClassesRequest request)
    {
        var definitions = request.ClassNames.Select(name => new ClassDefinition
        {
            Name = name,
            Accessibility = request.Accessibility,
            Modifier = request.Modifier,
        }).ToList();

        return Execute(definitions);
    }

    public CreateClassesResult Execute(IReadOnlyList<ClassDefinition> definitions)
    {
        var validationError = ValidateDefinitions(definitions);
        if (validationError.Length > 0)
        {
            return new CreateClassesResult
            {
                Error = validationError,
            };
        }

        var classes = definitions.Select(GenerateClass).ToList();
        return new CreateClassesResult
        {
            Classes = classes,
        };
    }

    private static string ValidateDefinitions(IReadOnlyList<ClassDefinition> definitions)
    {
        if (definitions.Count == 0)
        {
            return "At least one class name is required.";
        }

        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            var name = definition.Name;
            if (!Regex.IsMatch(name, @"\A[A-Z][A-Za-z0-9]*\z"))
            {
                return $"Invalid class name '{name}'. Start with an uppercase ASCII letter, followed by ASCII letters or digits.";
            }

            if (!seenNames.Add(name))
            {
                return $"Class name '{name}' appears more than once.";
            }

            if (!Enum.IsDefined(definition.Accessibility) || !Enum.IsDefined(definition.Modifier))
            {
                return $"Unsupported class options for '{name}'.";
            }
        }

        return string.Empty;
    }

    private static string GenerateClass(ClassDefinition definition)
    {
        var accessibility = definition.Accessibility.ToString().ToLowerInvariant();
        var modifier = string.Empty;
        if (definition.Modifier != ClassModifier.None)
        {
            modifier = definition.Modifier.ToString().ToLowerInvariant() + " ";
        }

        return $$"""
            {{accessibility}} {{modifier}}class {{definition.Name}}
            {
            }
            """;
    }
}
