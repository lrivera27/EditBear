namespace EditBear.Refactoring;

public class DescribeMemberChangesRequest :
    ICombinedRequest<ChangeMembersResult, MemberArguments, DescribeMemberChangesRequest>
{
    public required ChangeMembersResult Changes { get; set; }
    public required MemberArguments Options { get; set; }

    public static DescribeMemberChangesRequest From(ChangeMembersResult changes, MemberArguments options) =>
        new DescribeMemberChangesRequest { Changes = changes, Options = options };
}
