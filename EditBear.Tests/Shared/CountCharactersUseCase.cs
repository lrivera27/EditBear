namespace EditBear.Tests.Shared;

internal class CountCharactersUseCase : IUseCase<string, int>
{
    public int Calls { get; private set; }

    public Result<int> Execute(string request)
    {
        Calls++;

        return new Result<int>.Success(request.Length);
    }
}
