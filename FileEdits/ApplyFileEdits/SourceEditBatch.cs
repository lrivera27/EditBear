namespace EditBear.FileEdits;

internal static class SourceEditBatch
{
    public static PlannedSourceEdit[] Plan<TRequest>(
        IReadOnlyList<TRequest> requests,
        Func<TRequest, PlannedSourceEdit> plan)
    {
        if (requests.Count == 1)
        {
            var single = plan(requests[0]);
            return [single];
        }

        var plans = new PlannedSourceEdit[requests.Count];
        Parallel.For(0, requests.Count, index =>
        {
            plans[index] = plan(requests[index]);
        });

        return plans;
    }
}
