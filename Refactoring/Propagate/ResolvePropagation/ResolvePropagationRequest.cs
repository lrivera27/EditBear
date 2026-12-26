namespace EditBear.Refactoring;

public class ResolvePropagationRequest :
    ICombinedRequest<ParsePropagationResult, RefactoringProject, ResolvePropagationRequest>
{
    public required ParsePropagationResult Selection { get; set; }
    public required RefactoringProject Project { get; set; }

    public static ResolvePropagationRequest From(ParsePropagationResult selection, RefactoringProject project) =>
        new ResolvePropagationRequest { Selection = selection, Project = project };
}
