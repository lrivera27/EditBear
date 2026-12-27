using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class MapPropertiesRequest :
    ICombinedRequest<ResolvePropagationResult, RefactoringProject, MapPropertiesRequest>
{
    public required RefactoringProject Project { get; set; }
    public List<INamedTypeSymbol> Types { get; set; } = [];
    public List<SyntaxTree> Mappers { get; set; } = [];
    public List<string> Properties { get; set; } = [];
    public Dictionary<string, string> Overrides { get; set; } = [];
    public bool Discover { get; set; }
    public bool Multiple { get; set; }

    public static MapPropertiesRequest From(ResolvePropagationResult resolved, RefactoringProject project) =>
        new MapPropertiesRequest
        {
            Project = project,
            Types = resolved.Models
                .Select(model => model.Type)
                .ToList(),
            Mappers = resolved.Mappers,
            Properties = resolved.Properties.Keys.ToList(),
            Overrides = resolved.Overrides,
            Discover = resolved.Discover,
            Multiple = resolved.Multiple
        };
}
