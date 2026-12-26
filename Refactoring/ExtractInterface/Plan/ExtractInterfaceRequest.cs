namespace EditBear.Refactoring;

public class ExtractInterfaceRequest :
    ICombinedRequest<ResolveInterfaceSourceResult, RefactoringProject, ExtractInterfaceRequest>
{
    public required RefactoringProject Project { get; set; }
    public required ResolveInterfaceSourceResult Source { get; set; }

    public static ExtractInterfaceRequest From(ResolveInterfaceSourceResult source, RefactoringProject project) =>
        new ExtractInterfaceRequest { Project = project, Source = source };
}
