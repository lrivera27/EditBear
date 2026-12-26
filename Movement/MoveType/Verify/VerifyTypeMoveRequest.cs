using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class VerifyTypeMoveRequest
    : ICombinedRequest<Dictionary<MovementProject, CSharpCompilation>, PlanTypeMoveResult, VerifyTypeMoveRequest>
{
    public required Dictionary<MovementProject, CSharpCompilation> Projects { get; set; }
    public required Dictionary<string, List<string>> ExpectedBindings { get; set; }
    public required MovementPlan Plan { get; set; }

    public static VerifyTypeMoveRequest From(Dictionary<MovementProject, CSharpCompilation> projects, PlanTypeMoveResult proposal) =>
        new VerifyTypeMoveRequest { Projects = projects, ExpectedBindings = proposal.ExpectedBindings, Plan = proposal.Plan };
}
