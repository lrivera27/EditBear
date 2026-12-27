namespace EditBear.Movement;

public class ParseFileMoveUseCase : IUseCase<List<string>, PlanFileMoveRequest>
{
    public Result<PlanFileMoveRequest> Execute(List<string> arguments)
    {
        // Reject incomplete pairs and multiple files before any reads
        if (arguments is not [var source, var destination])
            return new Result<PlanFileMoveRequest>.Failure("Choose one source and one destination.");

        var request = new PlanFileMoveRequest { Source = source, Destination = destination };

        return new Result<PlanFileMoveRequest>.Success(request);
    }
}
