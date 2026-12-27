namespace EditBear.Tests.Shared;

internal class TrackingOrchestrator : IOrchestrator<string, int>
{
    public int Calls { get; private set; }

    public Result<int> Orchestrate(string request)
    {
        Calls++;

        return new Result<int>.Success(request.Length);
    }
}
