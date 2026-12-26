namespace EditBear.Refactoring;

public class GroupParametersRequest : ICombinedRequest<ParameterGroup, RefactoringProject, GroupParametersRequest>
{
    public required ParameterGroup Group { get; set; }
    public required RefactoringProject Project { get; set; }

    public static GroupParametersRequest From(ParameterGroup group, RefactoringProject project)
    {
        return new GroupParametersRequest { Group = group, Project = project };
    }
}
