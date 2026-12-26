namespace EditBear.Tests.Shared;

internal class ReadMemberNameUseCase : IUseCase<string, string>
{
    public int Calls { get; private set; }

    public Result<string> Execute(string selector)
    {
        Calls++;
        var member = selector[(selector.LastIndexOf('.') + 1)..];

        if (member.Length == 0)
        {
            return new Result<string>.Failure("Missing member name.");
        }

        return new Result<string>.Success(member);
    }
}
