namespace EditBear.Tests.Shared;

internal class CountMemberCharactersOrchestrator(
    ReadMemberNameUseCase readMemberName,
    CountCharactersUseCase countCharacters)
{
    public Result<int> Orchestrate(Result<string> selector)
    {
        if (selector is Result<string>.Success success && success.Value.Contains('.'))
        {
            selector = selector.Bind(readMemberName);
        }

        return selector.Bind(countCharacters);
    }
}
