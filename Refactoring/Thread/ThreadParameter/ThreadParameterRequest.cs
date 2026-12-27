namespace EditBear.Refactoring;

public class ThreadParameterRequest : ICombinedRequest<ThreadParameter, RefactoringProject, ThreadParameterRequest>
{
    public required ThreadParameter Parameter { get; set; }
    public required RefactoringProject Project { get; set; }

    public static ThreadParameterRequest From(ThreadParameter parameter, RefactoringProject project)
    {
        return new ThreadParameterRequest { Parameter = parameter, Project = project };
    }
}
