namespace EditBear.Tests.Shared;

public class DescribeCountUseCase : IUseCase<CombinedInput, string>
{
    public int Calls { get; private set; }

    public Result<string> Execute(CombinedInput request)
    {
        Calls++;

        return new Result<string>.Success($"{request.Name} {request.Count}");
    }
}
