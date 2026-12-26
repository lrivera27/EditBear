namespace EditBear.Refactoring;

public class AddUsingRequest : ICombinedRequest<ResolveMissingTypeResult, RefactoringStepRequest, AddUsingRequest>
{
    public required RefactoringProject Project { get; set; }
    public required ResolveMissingTypeResult Import { get; set; }

    public static AddUsingRequest From(ResolveMissingTypeResult import, RefactoringStepRequest step) =>
        new AddUsingRequest { Project = step.Project, Import = import };
}
