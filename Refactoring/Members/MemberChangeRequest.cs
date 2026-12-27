namespace EditBear.Refactoring;

public class MemberChangeRequest : ICombinedRequest<MemberSelection, MemberArguments, MemberChangeRequest>
{
    public required MemberSelection Selection { get; set; }
    public required MemberArguments Options { get; set; }

    public static MemberChangeRequest From(MemberSelection selection, MemberArguments options)
    {
        return new MemberChangeRequest { Selection = selection, Options = options };
    }
}
