namespace EditBear.Refactoring;

public class PlanPropagationRequest :
    ICombinedRequest<List<RefactoringEdit>, DeclarePropertiesResult, PlanPropagationRequest>
{
    public List<RefactoringEdit> Declarations { get; set; } = [];
    public List<RefactoringEdit> Mappings { get; set; } = [];
    public List<string> Names { get; set; } = [];

    public static PlanPropagationRequest From(List<RefactoringEdit> mappings, DeclarePropertiesResult declarations) =>
        new PlanPropagationRequest
        {
            Declarations = declarations.Edits,
            Mappings = mappings,
            Names = declarations.Names
        };
}
