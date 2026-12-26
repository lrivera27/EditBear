namespace EditBear.Generation;

public class ResolvePropertyTargetsUseCase(GenerationRules rules)
    : IUseCase<ResolvePropertyTargetsRequest, ResolvePropertyTargetsResult>
{
    public Result<ResolvePropertyTargetsResult> Execute(ResolvePropertyTargetsRequest request)
    {
        // Read-only properties require a constructor in every implementation
        var includeConstructor = request.Constructor || request.Properties.Any(property => !property.Writable);

        // Reserve the contract and property names across both languages
        var names = request.Properties
            .Select(property => property.Name)
            .Append(request.ContractName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets = new List<PropertyImplementationTarget>();

        // Resolve each destination in argument order and reject the first conflict
        foreach (var path in request.Outputs)
        {
            var target = ResolveTarget(path);

            if (target == null || !names.Add(target.ClassName))
                return new Result<ResolvePropertyTargetsResult>.Failure($"Invalid implementation destination: {path}");

            targets.Add(target);
        }

        // Use the same contract and constructor policy for every output
        var result = new ResolvePropertyTargetsResult
        {
            IncludeConstructor = includeConstructor,
            Targets = targets
        };

        return new Result<ResolvePropertyTargetsResult>.Success(result);
    }

    private PropertyImplementationTarget? ResolveTarget(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);

        if (!rules.ClassName(name))
            return null;

        if (path.StartsWith("--"))
            return null;

        var language = LanguageFor(path);

        if (language == null)
            return null;

        return new PropertyImplementationTarget { Path = path, ClassName = name, Language = language.Value };
    }

    private ImplementationLanguage? LanguageFor(string path)
    {
        var extension = Path
            .GetExtension(path)
            .ToLowerInvariant();

        return extension switch
        {
            ".cs" => ImplementationLanguage.CSharp,
            ".vb" => ImplementationLanguage.VisualBasic,
            _ => null
        };
    }
}
