namespace EditBear.Refactoring;

public class SelectMembersRequest : ICombinedRequest<MemberArguments, RefactoringProject, SelectMembersRequest>
{
    public required RefactoringProject Project { get; set; }
    public required MemberArguments Options { get; set; }

    public static SelectMembersRequest From(MemberArguments options, RefactoringProject project)
    {
        return new SelectMembersRequest { Project = project, Options = options };
    }
}
