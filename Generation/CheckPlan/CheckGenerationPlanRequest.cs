using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Generation;

public class CheckGenerationPlanRequest :
    ICombinedRequest<LoadServiceProjectResult, GenerationPlan, CheckGenerationPlanRequest>,
    ICombinedRequest<ResolveImplementationMethodResult, GenerationPlan, CheckGenerationPlanRequest>
{
    public required CSharpCompilation Compilation { get; set; }
    public required GenerationPlan Plan { get; set; }

    public static CheckGenerationPlanRequest From(LoadServiceProjectResult project, GenerationPlan plan)
    {
        return new CheckGenerationPlanRequest { Compilation = project.Compilation, Plan = plan };
    }

    public static CheckGenerationPlanRequest From(ResolveImplementationMethodResult method, GenerationPlan plan)
    {
        return new CheckGenerationPlanRequest { Compilation = method.Compilation, Plan = plan };
    }
}
