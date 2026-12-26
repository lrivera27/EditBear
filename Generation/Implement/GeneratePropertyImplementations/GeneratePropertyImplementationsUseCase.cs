using EditBear.Writing;

namespace EditBear.Generation;

public class GeneratePropertyImplementationsUseCase(
    CSharpPropertyRenderer csharp,
    VisualBasicPropertyRenderer visualBasic)
    : IUseCase<GeneratePropertyImplementationsRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(GeneratePropertyImplementationsRequest request)
    {
        // Render the resolved classes in the requested output order
        var changes = new List<SourceChange>();

        foreach (var target in request.Targets)
        {
            var renderer = RendererFor(target.Language);

            if (renderer == null)
                return new Result<GenerationPlan>.Failure($"Invalid implementation destination: {target.Path}");

            var text = renderer.Render(request.Contract, target.ClassName, request.IncludeConstructor);
            changes.Add(new SourceChange { Path = target.Path, Text = text });
        }

        // Count generated properties across all outputs and preserve the source snapshot
        var count = request.Contract.Properties.Count * changes.Count;
        var plan = new GenerationPlan
        {
            Changes = changes,
            PropertyCount = count,
            ConstructorAssignments = request.IncludeConstructor ? count : 0,
            ContractPath = request.Contract.Path,
            OriginalContract = request.Contract.Source
        };

        return new Result<GenerationPlan>.Success(plan);
    }

    private IPropertyImplementationRenderer? RendererFor(ImplementationLanguage language) => language switch
    {
        ImplementationLanguage.CSharp => csharp,
        ImplementationLanguage.VisualBasic => visualBasic,
        _ => null
    };
}
