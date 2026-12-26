namespace EditBear.Movement;

public class PlanFileMoveUseCase(MovementPaths paths) : IUseCase<PlanFileMoveRequest, MovementPlan>
{
    public Result<MovementPlan> Execute(PlanFileMoveRequest request)
    {
        var source = request.Source;
        var destination = request.Destination;

        try
        {
            // Read the original bytes before checking the destination
            var invalid = paths.Validate(source, allowVisualBasic: true);

            if (invalid != null)
                return new Result<MovementPlan>.Failure(invalid);

            var full = Path.GetFullPath(source);
            var removal = new Removal { Path = full, Original = File.ReadAllBytes(full) };

            // Require an unused destination with the same extension
            var problem = ValidateDestination(source, destination);

            if (problem != null)
                return new Result<MovementPlan>.Failure(problem);

            // Reuse the same bytes for the copy and the removal check
            var plan = new MovementPlan { Removals = [removal], CopyDestination = destination };

            return new Result<MovementPlan>.Success(plan);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new Result<MovementPlan>.Failure(exception.Message);
        }
    }

    private string? ValidateDestination(string source, string destination)
    {
        var invalid = paths.Validate(destination, create: true, allowVisualBasic: true);

        if (invalid != null)
            return invalid;

        var original = Path.GetExtension(source);
        var extension = Path.GetExtension(destination);

        return extension.Equals(original, StringComparison.OrdinalIgnoreCase) ? null : "Keep the source extension.";
    }
}
