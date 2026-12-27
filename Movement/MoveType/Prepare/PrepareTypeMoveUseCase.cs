namespace EditBear.Movement;

public class PrepareTypeMoveUseCase(MovementPaths paths) : IUseCase<PrepareTypeMoveRequest, PrepareTypeMoveResult>
{
    public Result<PrepareTypeMoveResult> Execute(PrepareTypeMoveRequest request)
    {
        try
        {
            // Resolve absolute paths while validating the original user input
            var source = Path.GetFullPath(request.Source);
            var target = Path.GetFullPath(request.Target);
            var invalid = paths.Validate(request.Source) ?? paths.Validate(request.Target, create: true);

            if (invalid != null)
                return new Result<PrepareTypeMoveResult>.Failure(invalid);

            // Preserve the original source bytes for the removal check
            var result = new PrepareTypeMoveResult
            {
                Source = new Removal { Path = source, Original = File.ReadAllBytes(source) },
                Target = target,
                Namespace = request.Namespace
            };

            return new Result<PrepareTypeMoveResult>.Success(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<PrepareTypeMoveResult>.Failure(exception.Message);
        }
    }
}
